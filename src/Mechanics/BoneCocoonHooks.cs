using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace Osty.Mechanics;

[HarmonyPatch(typeof(Hook), nameof(Hook.BeforeCardPlayed))]
internal static class BoneCocoonBeforeCardPlayedPatch
{
    private static void Prefix(ICombatState combatState, CardPlay cardPlay) =>
        BoneCocoonService.OnBeforeCardPlayed(combatState, cardPlay);
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardPlayed))]
internal static class BoneCocoonAfterCardPlayedPatch
{
    private static void Postfix(ICombatState combatState, CardPlay cardPlay, ref Task __result) =>
        __result = RunAfter(__result, combatState, cardPlay);

    private static async Task RunAfter(Task original, ICombatState combatState, CardPlay cardPlay)
    {
        await original;
        BoneCocoonService.OnAfterCardPlayed(combatState, cardPlay);
    }
}

[HarmonyPatch(typeof(Hook), "ModifyDamageInternal")]
internal static class BoneCocoonModifyDamagePatch
{
    private static void Prefix(ICombatState combatState, Creature? target, ref decimal damage, ValueProp props,
        CardModel? cardSource)
    {
        int bonus = BoneCocoonService.GetDamageAddition(combatState, cardSource, target, props);
        if (bonus > 0)
            damage += bonus;
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterDamageGiven))]
internal static class BoneCocoonAfterDamageGivenPatch
{
    private static void Prefix(ICombatState combatState, Creature target, ValueProp props, CardModel? cardSource) =>
        BoneCocoonService.MarkTargetDamaged(combatState, cardSource, target, props);
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyBlock))]
internal static class BoneCocoonModifyBlockPatch
{
    private static void Prefix(ICombatState combatState, Creature target, ref decimal block, ValueProp props,
        CardModel? cardSource)
    {
        int bonus = BoneCocoonService.GetBlockAddition(combatState, cardSource, target, props);
        if (bonus > 0)
            block += bonus;
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterBlockGained))]
internal static class BoneCocoonAfterBlockGainedPatch
{
    private static void Prefix(ICombatState combatState, Creature creature, ValueProp props, CardModel? cardSource) =>
        BoneCocoonService.MarkTargetBlocked(combatState, cardSource, creature, props);
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyEnergyCostInCombat))]
internal static class BoneCocoonModifyEnergyCostPatch
{
    private static void Postfix(ICombatState combatState, CardModel card, ref decimal __result) =>
        __result = BoneCocoonService.ApplyEnergyDiscount(combatState, card, __result);
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterDeath))]
internal static class BoneCocoonAfterDeathPatch
{
    private static void Postfix(Creature creature, ref Task __result)
    {
        if (creature.Player is not null)
            __result = HandleDeath(__result, creature);
    }

    private static async Task HandleDeath(Task original, Creature creature)
    {
        await original;
        BoneMassService.DiscardPendingLethalPostLoss(creature);
        await BoneCocoonService.HatchAllForHolderAsync(new ThrowingPlayerChoiceContext(), creature);
    }
}

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Heal))]
internal static class OstyPlayerReviveFlushPatch
{
    private static void Prefix(Creature creature, out bool __state) => __state = !creature.IsAlive;

    private static void Postfix(Creature creature, bool __state, ref Task __result)
    {
        if (__state && creature.Player is not null)
            __result = HandleRevive(__result, creature);
    }

    private static async Task HandleRevive(Task original, Creature creature)
    {
        await original;
        if (creature.IsAlive && creature.Player is { } player)
        {
            await BoneCocoonService.FlushPendingReviveReturnsAsync(player);
            await BoneDebtService.FlushPendingReviveDebtsAsync(player);
        }
    }
}
