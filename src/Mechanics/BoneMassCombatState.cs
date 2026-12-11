using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Osty.Mechanics;

internal sealed class BoneMassCombatState
{
    public int MaxBoneMassThisCombat { get; private set; }
    public int StripsThisTurn { get; private set; }
    public bool LostBoneThisTurn { get; private set; }
    public int CollapsesThisTurn { get; private set; }
    public int CollapsesThisCombat { get; private set; }
    public bool HasCollapsedThisCombat { get; private set; }
    private int _fetchesThisTurn;
    public int UnbrokenTriggersThisTurn { get; set; }
    public int OssuaryDrawsThisTurn { get; set; }
    public bool QuickSplintZeroBonusUsedThisTurn { get; set; }
    public bool PlayedUnleashOrRampageThisTurn { get; set; }
    public bool BoneRubbingUsedThisTurn { get; set; }
    public bool OverclockedEnergyUsedThisRound { get; set; }
    public bool PendingOverclockedEnergy { get; set; }
    public int PendingNextTurnEnergy { get; set; }
    public int PendingIncomingHpLoss { get; set; }
    public List<Func<Task>> PendingLethalPostLossCallbacks { get; } = [];
    public int SwornMasterPlaysUsedThisTurn { get; set; }

    internal void BeginTurn()
    {
        StripsThisTurn = 0;
        LostBoneThisTurn = false;
        CollapsesThisTurn = 0;
        _fetchesThisTurn = 0;
        UnbrokenTriggersThisTurn = 0;
        OssuaryDrawsThisTurn = 0;
        QuickSplintZeroBonusUsedThisTurn = false;
        PlayedUnleashOrRampageThisTurn = false;
        BoneRubbingUsedThisTurn = false;
        OverclockedEnergyUsedThisRound = false;
        SwornMasterPlaysUsedThisTurn = 0;
    }

    internal void RecordFreeStrip() => StripsThisTurn++;

    public bool IsFirstFetch() => _fetchesThisTurn++ == 0;

    internal void RecordGrowth(int currentAmount)
    {
        MaxBoneMassThisCombat = System.Math.Max(MaxBoneMassThisCombat, currentAmount);
    }

    internal void RecordLoss(int previousAmount, int currentAmount, bool isStrip)
    {
        if (currentAmount >= previousAmount)
            return;

        LostBoneThisTurn = true;
        if (isStrip)
            StripsThisTurn++;

        if (currentAmount == 0)
        {
            CollapsesThisTurn++;
            CollapsesThisCombat++;
            HasCollapsedThisCombat = true;
        }
    }

    internal void RecordSimulatedCollapse()
    {
        CollapsesThisTurn++;
        CollapsesThisCombat++;
        HasCollapsedThisCombat = true;
    }
}
