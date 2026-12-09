using System;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Osty.Mechanics;
using Osty.Powers;

namespace Osty.Visuals;

internal static class OstyPendingDebtDisplay
{
    private static readonly Action<PowerModel, Creature> SetOwner =
        AccessTools.MethodDelegate<Action<PowerModel, Creature>>(
            AccessTools.PropertySetter(typeof(PowerModel), nameof(PowerModel.Owner)));
    private static readonly Action<NPowerContainer, PowerModel> AddStatus =
        AccessTools.MethodDelegate<Action<NPowerContainer, PowerModel>>(
            AccessTools.DeclaredMethod(typeof(NPowerContainer), "Add", [typeof(PowerModel)]));
    private static readonly Action<NPowerContainer, PowerModel> RemoveStatus =
        AccessTools.MethodDelegate<Action<NPowerContainer, PowerModel>>(
            AccessTools.DeclaredMethod(typeof(NPowerContainer), "Remove", [typeof(PowerModel)]));

    public static void Attach(NCreature node, Player player)
    {
        var row = node.GetNode<NCreatureStateDisplay>("%HealthBar").GetNode<NPowerContainer>("%PowerContainer");
        var tree = node.GetTree();
        PendingDebtPower? status = null;

        void Refresh()
        {
            int amount = BoneDebtService.PendingTurnEndPenalty(player);
            if (amount > 0)
            {
                if (status is null)
                {
                    status = (PendingDebtPower)ModelDb.Power<PendingDebtPower>().ToMutable();
                    SetOwner(status, player.Creature);
                    status.SetPendingDebt(amount);
                    AddStatus(row, status);
                }
                else
                {
                    status.SetPendingDebt(amount);
                }
            }
            else if (status is not null)
            {
                if (CombatManager.Instance.IsInProgress)
                    RemoveStatus(row, status);
                else
                    row.GetChildren().OfType<NPower>().FirstOrDefault(power => power.Model == status)?.Hide();
                status = null;
            }
        }

        tree.ProcessFrame += Refresh;
        node.TreeExiting += () => tree.ProcessFrame -= Refresh;
    }
}
