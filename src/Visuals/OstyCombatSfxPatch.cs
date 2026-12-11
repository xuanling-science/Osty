using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;
using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;

namespace Osty.Visuals;

[HarmonyPatch(typeof(CreatureCmd), "ApplyDamageResults")]
internal static class OstyCombatSfxPatch
{
    private static void Prefix(DamageResults results, out List<Creature>? __state)
    {
        HashSet<Creature>? played = null;
        __state = null;

        foreach (DamageResult result in results.AllResults())
        {
            var receiver = result.Receiver;
            if (receiver.GetPower<BoneMassPower>() is not null &&
                result.UnblockedDamage > 0 &&
                ReferenceEquals(result, results.original))
            {
                BoneMassService.State(receiver).PendingIncomingHpLoss = result.UnblockedDamage;
                __state ??= [];
                __state.Add(receiver);
            }

            if (receiver.Player?.Character is Ribwright)
            {
                played ??= [];
                if (played.Add(receiver))
                {
                    int boneAbsorbed = receiver.GetPower<BoneMassPower>()?.PendingAbsorption ?? 0;
                    bool hpHit = result.UnblockedDamage > 0 && !result.Props.HasFlag(ValueProp.Unblockable);
                    int totalImpact = boneAbsorbed + (hpHit ? result.UnblockedDamage : 0);
                    if (totalImpact > 0)
                        SfxCmd.PlayDamage(ModelDb.Monster<VanillaOsty>(), totalImpact);
                }
            }
            else if (receiver.CombatState is { } combat)
            {
                foreach (var ally in combat.Allies)
                {
                    if (ally.Player?.Character is Ribwright &&
                        ally.GetPower<SharedMarrowPower>() is { PendingCover: > 0 } shared &&
                        shared.BoundAlly == receiver)
                    {
                        played ??= [];
                        if (played.Add(ally))
                            SfxCmd.PlayDamage(ModelDb.Monster<VanillaOsty>(), shared.PendingCover);
                    }
                }
            }
        }
    }

    private static void Postfix(List<Creature>? __state, ref Task __result)
    {
        if (__state is { Count: > 0 })
            __result = FinishApplyAsync(__result, __state);
    }

    private static async Task FinishApplyAsync(Task original, List<Creature> tracked)
    {
        await original;
        foreach (var creature in tracked)
        {
            if (BoneMassService.ExistingState(creature) is not { } state)
                continue;
            state.PendingIncomingHpLoss = 0;
            // If post-Osty modifiers (e.g. Buffer) kept HP > 0, flush deferred collapse now.
            // If HP == 0, wait for Hook.AfterPreventingDeath (Fairy/Lizard Tail) or Hook.AfterDeath.
            if (creature.IsAlive && creature.CurrentHp > 0 && state.PendingLethalPostLossCallbacks.Count > 0)
                await BoneMassService.FlushPendingLethalPostLossAsync(creature);
        }
    }
}
