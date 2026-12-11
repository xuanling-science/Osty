using System.Collections.Generic;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using Osty.Relics;

namespace Osty.Mechanics;

[HarmonyPatch(typeof(Hook), nameof(Hook.BeforeSideTurnStart))]
internal static class BoneTurnPatch
{
    private static void Prefix(CombatSide side, IReadOnlyList<Creature> participants)
    {
        if (side != CombatSide.Player)
            return;
        foreach (Creature creature in participants)
        {
            if (creature.Player is not { } player)
                continue;
            BoneMassService.State(creature).BeginTurn();
            GripTossService.ExistingState(creature)?.BeginTurn();
            BoneDebtService.ExistingState(creature)?.BeginTurn();
            foreach (var relic in player.Relics)
            {
                if (relic is IOstyTurnStatusRelic statusRelic)
                    statusRelic.OnPlayerTurnBegin();
            }
        }
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterEnergyReset))]
internal static class BonePendingEnergyPatch
{
    private static void Postfix(Player player, ref Task __result)
    {
        if (BoneMassService.ExistingState(player.Creature) is { PendingNextTurnEnergy: > 0 })
            __result = PayOutAsync(__result, player);
    }

    private static async Task PayOutAsync(Task original, Player player)
    {
        await original;
        if (!player.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        if (BoneMassService.ExistingState(player.Creature) is not { PendingNextTurnEnergy: > 0 } state)
            return;
        int energy = state.PendingNextTurnEnergy;
        state.PendingNextTurnEnergy = 0;
        await PlayerCmd.GainEnergy(energy, player);
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterPreventingDeath))]
internal static class BoneAfterPreventingDeathPatch
{
    private static void Postfix(Creature creature, ref Task __result)
    {
        if (BoneMassService.ExistingState(creature) is { PendingLethalPostLossCallbacks.Count: > 0 })
            __result = FlushAsync(__result, creature);
    }

    private static async Task FlushAsync(Task original, Creature creature)
    {
        await original;
        await BoneMassService.FlushPendingLethalPostLossAsync(creature);
    }
}
