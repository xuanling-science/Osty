using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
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
