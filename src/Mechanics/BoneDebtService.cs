using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Cards;
using Osty.Powers;
using Osty.Relics;
using Osty.Visuals;

namespace Osty.Mechanics;

internal static class BoneDebtService
{
    private static readonly ConditionalWeakTable<ICombatState, ConditionalWeakTable<Creature, BoneDebtCombatState>> States = new();

    public static BoneDebtCombatState State(Creature owner) =>
        States.GetOrCreateValue(owner.CombatState ?? throw new InvalidOperationException("Bone Debt is combat-only."))
            .GetOrCreateValue(owner);

    public static BoneDebtCombatState? ExistingState(Creature? owner) =>
        owner?.CombatState is { } combat && States.TryGetValue(combat, out var players) &&
        players.TryGetValue(owner, out var state) ? state : null;

    public static int ResolvedThisCombat(Creature? owner) =>
        owner?.CombatState is not null && CombatManager.Instance.IsInProgress
            ? ExistingState(owner)?.DebtsResolvedThisCombat ?? 0
            : 0;

    public static int DefaultsThisCombat(Creature? owner) =>
        owner?.CombatState is not null && CombatManager.Instance.IsInProgress
            ? ExistingState(owner)?.DefaultsThisCombat ?? 0
            : 0;

    public static OstyBoneDebt[] HandDebts(Player player) =>
        PileType.Hand.GetPile(player).Cards.OfType<OstyBoneDebt>().ToArray();

    public static OstyBoneDebt[] HandDebtsPrioritizingUnchained(Player player)
    {
        var all = HandDebts(player);
        return all.Where(card => !IsChained(card)).Concat(all.Where(IsChained)).ToArray();
    }

    public static bool IsChained(CardModel card) =>
        card is OstyBoneDebt && card.Pile?.Type == PileType.Hand &&
        ExistingState(card.Owner.Creature)?.ChainedDebts.Contains(card) == true;

    public static int PendingTurnEndPenalty(Player player)
    {
        var owner = player.Creature;
        if (owner.CombatState is null || !owner.IsAlive || !CombatManager.Instance.IsInProgress)
            return 0;

        int unchained = 0;
        foreach (var card in PileType.Hand.GetPile(player).Cards)
        {
            if (card is OstyBoneDebt && !IsChained(card))
                unchained++;
        }

        int overflow = ExistingState(owner)?.PendingOverflowDebts ?? 0;
        return (unchained + overflow) * CollectionPenalty(owner);
    }

    public static int ChainAllInHand(Player player)
    {
        var debts = HandDebts(player);
        int newlyChained = 0;
        foreach (var debt in debts)
        {
            if (ChainCard(debt, playSfx: false))
                newlyChained++;
        }
        if (newlyChained > 0)
            OstyDebtSfx.ChainLock();
        return newlyChained;
    }

    public static bool ChainCard(CardModel card, bool playSfx = true)
    {
        if (card is not OstyBoneDebt || card.Pile?.Type != PileType.Hand)
            return false;
        var state = State(card.Owner.Creature);
        if (!state.ChainedDebts.Add(card))
            return false;
        if (playSfx)
            OstyDebtSfx.ChainLock();
        return true;
    }

    public static void UnchainOnLeaveHand(CardModel card)
    {
        if (card is OstyBoneDebt && ExistingState(card.Owner.Creature) is { } state)
            state.ChainedDebts.Remove(card);
    }

    public static void UnchainAllAtTurnStart(Creature owner)
    {
        if (ExistingState(owner) is not { } state || state.ChainedDebts.Count == 0)
            return;
        state.RecentlyUnchained.Clear();
        state.RecentlyUnchained.AddRange(state.ChainedDebts);
        state.ChainedDebts.Clear();
        OstyDebtSfx.ChainUnlock();
    }

    public static void OnDebtEnteredHand(CardModel card)
    {
        if (card is OstyBoneDebt && card.Pile?.Type == PileType.Hand &&
            card.Owner.Creature.HasPower<DeferPaymentPower>())
        {
            ChainCard(card, playSfx: true);
        }
    }

    public static int CollectionPenalty(Creature owner) =>
        owner.HasPower<BoneCreditorPower>() ? 2 : 4;

    public static int TossPenalty(Creature owner) =>
        owner.HasPower<BoneCreditorPower>() ? 1 : 2;

    public static async Task GrantDebtToLenderAsync(PlayerChoiceContext context, Player debtOwner)
    {
        if (debtOwner.Creature.CombatState is null || CombatManager.Instance.IsOverOrEnding)
            return;

        var state = State(debtOwner.Creature);
        if (!debtOwner.Creature.IsAlive)
        {
            state.PendingReviveDebts++;
            return;
        }

        if (PileType.Hand.GetPile(debtOwner).Cards.Count < 10)
        {
            await OstyBoneDebt.CreateInHandAsync(debtOwner, 1);
            return;
        }

        state.PendingOverflowDebts++;
        debtOwner.PlayerCombatState?.RecalculateCardValues();
    }

    public static void ScheduleFlushOverflowDebts(Player player)
    {
        if (!player.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        if (ExistingState(player.Creature) is not { PendingOverflowDebts: > 0, IsFlushingOverflowDebts: false })
            return;
        if (PileType.Hand.GetPile(player).Cards.Count >= 10)
            return;
        _ = FlushPendingOverflowDebtsAsync(player);
    }

    public static async Task FlushPendingOverflowDebtsAsync(Player player)
    {
        if (!player.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        if (ExistingState(player.Creature) is not { } state || state.IsFlushingOverflowDebts)
            return;

        state.IsFlushingOverflowDebts = true;
        try
        {
            while (state.PendingOverflowDebts > 0 && player.Creature.IsAlive &&
                !CombatManager.Instance.IsOverOrEnding &&
                PileType.Hand.GetPile(player).Cards.Count < 10)
            {
                state.PendingOverflowDebts--;
                await OstyBoneDebt.CreateInHandAsync(player, 1);
            }
        }
        finally
        {
            state.IsFlushingOverflowDebts = false;
        }
    }

    public static async Task FlushPendingReviveDebtsAsync(Player player)
    {
        if (!player.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        if (ExistingState(player.Creature) is not { PendingReviveDebts: > 0 } state)
            return;

        int count = state.PendingReviveDebts;
        state.PendingReviveDebts = 0;
        var ctx = new ThrowingPlayerChoiceContext();
        for (int i = 0; i < count; i++)
            await GrantDebtToLenderAsync(ctx, player);
    }

    public static async Task CollectTurnEndDebtsAsync(PlayerChoiceContext context, Player player)
    {
        var owner = player.Creature;
        if (!owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        var state = State(owner);
        var unchained = HandDebts(player).Where(card => !IsChained(card)).ToArray();
        int index = 0;
        foreach (var debt in unchained)
        {
            if (!owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
                break;
            if (debt.Pile?.Type != PileType.Hand || IsChained(debt))
                continue;
            await CollectSingleDebtAsync(context, player, debt, index++);
        }

        // Settle any full-hand overflow debts still pending at collection time as normal defaults.
        while (state.PendingOverflowDebts > 0 && owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
        {
            state.PendingOverflowDebts--;
            int penalty = CollectionPenalty(owner);
            state.DebtsResolvedThisCombat++;
            state.DefaultsThisCombat++;
            player.PlayerCombatState?.RecalculateCardValues();
            OstyDebtSfx.DebtCollect(index);
            int totalPenaltyLost = await ApplyDebtPenaltyAsync(context, owner, penalty);
            if (owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
                await DispatchDebtConsumedAsync(context, owner, index, isDefault: true, totalPenaltyLost: totalPenaltyLost);
            index++;
        }

        state.TurnEndCollectionFinishedThisTurn = true;
    }

    public static async Task<bool> CollectSingleDebtAsync(PlayerChoiceContext context, Player player,
        OstyBoneDebt debt, int sequenceIndex = 0)
    {
        var owner = player.Creature;
        if (debt.Pile?.Type != PileType.Hand || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return false;

        var state = State(owner);
        GripTossService.Release(debt);
        state.ChainedDebts.Remove(debt);

        int penalty = CollectionPenalty(owner);
        state.SuppressAutoDebtConsumeDispatch = true;
        try
        {
            await CardCmd.Exhaust(context, debt);
        }
        finally
        {
            state.SuppressAutoDebtConsumeDispatch = false;
        }

        state.DebtsResolvedThisCombat++;
        state.DefaultsThisCombat++;
        player.PlayerCombatState?.RecalculateCardValues();

        OstyDebtSfx.DebtCollect(sequenceIndex);
        int totalPenaltyLost = await ApplyDebtPenaltyAsync(context, owner, penalty);
        if (owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await DispatchDebtConsumedAsync(context, owner, sequenceIndex, isDefault: true, totalPenaltyLost: totalPenaltyLost);
        return true;
    }

    public static async Task<int> ApplyDebtPenaltyAsync(PlayerChoiceContext context, Creature owner, int penalty)
    {
        if (penalty <= 0 || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return 0;

        int currentBone = BoneMassService.Current(owner);
        int boneLost = Math.Min(currentBone, penalty);
        int hpLost = penalty - boneLost;

        int actualBoneLost = 0;
        if (boneLost > 0)
            actualBoneLost = await BoneMassService.SpendAsync(context, owner, isStrip: false, limit: boneLost);

        int actualHpLost = 0;
        if (hpLost > 0 && owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
        {
            int hpBefore = owner.CurrentHp;
            await CreatureCmd.Damage(context, owner, hpLost, ValueProp.Unblockable | ValueProp.Unpowered, owner);
            actualHpLost = Math.Max(0, hpBefore - owner.CurrentHp);
        }

        return actualBoneLost + actualHpLost;
    }

    public static async Task OnCardExhaustedAsync(PlayerChoiceContext context, CardModel card)
    {
        if (card is not OstyBoneDebt)
            return;
        var owner = card.Owner.Creature;
        if (owner.CombatState is null)
            return;
        var state = State(owner);
        state.ChainedDebts.Remove(card);
        if (state.SuppressAutoDebtConsumeDispatch)
            return;

        state.DebtsResolvedThisCombat++;
        card.Owner.PlayerCombatState?.RecalculateCardValues();
        if (owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await DispatchDebtConsumedAsync(context, owner);
    }

    internal static async Task RecordAndDispatchAfterTossPenaltyAsync(PlayerChoiceContext context, Creature owner,
        bool wasExhausted, int totalPenaltyLost)
    {
        if (owner.CombatState is null)
            return;
        var state = State(owner);
        state.DefaultsThisCombat++;
        if (wasExhausted)
            state.DebtsResolvedThisCombat++;
        owner.Player?.PlayerCombatState?.RecalculateCardValues();
        if (!owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        if (wasExhausted)
            await DispatchDebtConsumedAsync(context, owner, isDefault: true, totalPenaltyLost: totalPenaltyLost);
        else
            await DispatchDefaultPenaltyAuraAsync(context, owner, totalPenaltyLost);
    }

    public static async Task DispatchDebtConsumedAsync(PlayerChoiceContext context, Creature owner, int sequenceIndex = 0,
        bool isDefault = false, int totalPenaltyLost = 0)
    {
        if (owner.CombatState is not { } combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        var state = State(owner);
        if (state.PendingMortgageGrowCharges.Count > 0)
        {
            int grow = state.PendingMortgageGrowCharges.Dequeue();
            await BoneMassService.GrowAsync(context, owner, grow);
        }

        if (owner.CombatState != combat || CombatManager.Instance.IsOverOrEnding)
            return;

        if (owner.GetPower<UsuryBacklashPower>() is { } backlash &&
            owner.Player is { } player &&
            combat.HittableEnemies is { Count: > 0 } enemies &&
            player.RunState.Rng.CombatTargets.NextItem(enemies) is { } target)
        {
            backlash.ShowTrigger();
            OstyDebtSfx.UsuryProc(sequenceIndex);
            int dmg = isDefault ? backlash.Amount * 2 : backlash.Amount;
            await CreatureCmd.Damage(context, target, dmg, ValueProp.Unpowered, owner);
        }

        if (isDefault)
            await DispatchDefaultPenaltyAuraAsync(context, owner, totalPenaltyLost);

        if (owner.CombatState != combat || CombatManager.Instance.IsOverOrEnding)
            return;

        if (!state.CollectorSealTriggeredThisTurn &&
            owner.Player?.Relics.OfType<DebtCollectorSeal>().FirstOrDefault() is { } seal)
        {
            state.CollectorSealTriggeredThisTurn = true;
            seal.MarkUsedThisTurn();
            seal.Flash();
            await BoneMassService.GrowAsync(context, owner, 3);
            if (owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
                await CreatureCmd.GainBlock(owner, 3, ValueProp.Unpowered, null);
        }
    }

    private static async Task DispatchDefaultPenaltyAuraAsync(PlayerChoiceContext context, Creature owner, int totalPenaltyLost)
    {
        if (totalPenaltyLost <= 0 || owner.CombatState is not { } combat ||
            !owner.IsAlive || CombatManager.Instance.IsOverOrEnding ||
            owner.GetPower<DebtShiftAuraPower>() is not { } aura ||
            combat.HittableEnemies is not { Count: > 0 } enemies)
            return;

        aura.ShowTrigger();
        var targets = enemies.ToArray();
        await CreatureCmd.Damage(context, targets, totalPenaltyLost * 3 * aura.Amount, ValueProp.Unpowered, owner);
        if (owner.CombatState != combat || CombatManager.Instance.IsOverOrEnding)
            return;
        foreach (var enemy in combat.HittableEnemies.ToArray())
            await PowerCmd.Apply<VulnerablePower>(context, enemy, aura.Amount, owner, null);
    }
}
