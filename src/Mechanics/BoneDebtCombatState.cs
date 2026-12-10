using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Models;

namespace Osty.Mechanics;

internal sealed class BoneDebtCombatState
{
    public int DebtsResolvedThisCombat { get; set; }
    public int DefaultsThisCombat { get; set; }
    public bool CollectorSealTriggeredThisTurn { get; set; }
    public bool PawnReceiptUsedThisTurn { get; set; }
    public bool DeferDrawRegisteredThisTurn { get; set; }
    public bool SuppressAutoDebtConsumeDispatch { get; set; }
    public int PendingOverflowDebts { get; set; }
    public int PendingReviveDebts { get; set; }
    public bool TurnEndCollectionFinishedThisTurn { get; set; }
    public bool IsFlushingOverflowDebts { get; set; }
    public HashSet<CardModel> ChainedDebts { get; } = new(ReferenceEqualityComparer.Instance);
    public Queue<int> PendingMortgageGrowCharges { get; } = new();
    public List<CardModel> RecentlyUnchained { get; } = [];

    public void BeginTurn()
    {
        CollectorSealTriggeredThisTurn = false;
        PawnReceiptUsedThisTurn = false;
        DeferDrawRegisteredThisTurn = false;
        TurnEndCollectionFinishedThisTurn = false;
        PendingMortgageGrowCharges.Clear();
    }
}
