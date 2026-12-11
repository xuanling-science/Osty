using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Cards;
using Osty.Mechanics;

namespace Osty.Powers;

public sealed class EmberBetweenFingersPower() : OstyBuff("ember_between_fingers")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP"), BoneTips.For("TOSS")];
}

public sealed class ShatterSplashPower() : OstyBuff("shatter_splash")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("COLLAPSE")];
}

public sealed class QuickReloadPower() : OstyBuff("poised_toss", fallbackIcon: "quick_reload")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player.Creature != Owner || !Owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        for (int i = 0; i < Amount; i++)
        {
            if (CombatManager.Instance.IsOverOrEnding || !GripTossService.CanToss(Owner) ||
                GripTossService.Hand(player).Count == 0)
                break;

            CardModel? chosen = null;
            while (!CombatManager.Instance.IsOverOrEnding && GripTossService.CanToss(Owner) &&
                GripTossService.Hand(player).Count > 0)
            {
                var prefs = new CardSelectorPrefs(new LocString("gameplay_ui", "OSTY-SELECT_TOSS"), 1);
                chosen = (await CardSelectCmd.FromHand(context, player, prefs, null, this)).FirstOrDefault();
                if (chosen is null || chosen.Pile?.Type == PileType.Hand)
                    break;
            }
            if (chosen is null || chosen.Pile?.Type != PileType.Hand || CombatManager.Instance.IsOverOrEnding)
                break;

            Flash();
            await GripTossService.TossCardAsync(context, chosen);
        }
    }
}

public sealed class ReTossPower() : OstyBuff("re_toss", fallbackIcon: "power_pitch")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    public override Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants) =>
        side == Owner.Side && participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}

public sealed class PowerPitchPower() : OstyBuff("power_pitch")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP"), BoneTips.For("TOSS")];
}

public sealed class FullGraspPower() : OstyBuff("full_grasp")
{
    private int _threshold = int.MaxValue;

    public int Threshold => _threshold == int.MaxValue ? 3 : _threshold;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Threshold", 3)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP")];

    internal void RegisterThreshold(int threshold)
    {
        _threshold = Math.Min(_threshold, threshold);
        DynamicVars["Threshold"].BaseValue = _threshold;
    }

    internal async Task TriggerAtTurnEndAsync(PlayerChoiceContext context, int grippedCount)
    {
        if (grippedCount < Threshold || !Owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        ShowTrigger();
        await PowerCmd.Apply<DrawCardsNextTurnPower>(context, Owner, Amount, Owner, null);
    }
}

public sealed class DebtShiftAuraPower() : OstyBuff("debt_shift_aura")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("DEFAULT"), HoverTipFactory.FromPower<VulnerablePower>()];
}

public sealed class OssifyExcessPower() : OstyBuff("ossify_excess")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER")];

    public override async Task BeforeSideTurnStart(PlayerChoiceContext context, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side != Owner.Side || !participants.Contains(Owner) || !Owner.IsAlive || Owner.Block <= 0)
            return;
        int pct = Math.Min(100, Amount);
        int gain = Math.Min(Owner.Block, (int)Math.Ceiling(Owner.Block * pct / 100m));
        if (gain <= 0)
            return;
        Flash();
        await CreatureCmd.LoseBlock(context, Owner, gain, Owner);
        await BoneMassService.GrowAsync(context, Owner, gain, source: null);
    }
}

public sealed class StripToAmmoPower() : OstyBuff("strip_to_ammo")
{
    private int _threshold = int.MaxValue;

    public int Threshold => _threshold == int.MaxValue ? 4 : _threshold;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Threshold", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("BONE_MASS_POWER"), HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("GRIP")];

    internal void RegisterThreshold(int threshold)
    {
        _threshold = Math.Min(_threshold, threshold);
        DynamicVars["Threshold"].BaseValue = _threshold;
    }
}

public sealed class SharedMarrowPower() : OstyBuff("shared_marrow")
{
    public const int PlaysPerTurnLimit = 5;
    private Creature? _boundAlly;
    private int _pendingCover;

    internal Creature? BoundAlly => _boundAlly;
    internal int PendingCover => _pendingCover;
    public override PowerStackType StackType => PowerStackType.Single;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new StringVar("AllyName", ""), new DynamicVar("Limit", PlaysPerTurnLimit), new DynamicVar("Grow", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW"), BoneTips.For("BONE_MASS_POWER")];

    internal void BindAlly(Creature ally)
    {
        _boundAlly = ally;
        if (DynamicVars["AllyName"] is StringVar nameVar)
            nameVar.StringValue = ally.Player?.Character.Title.GetFormattedText() ?? ally.Name;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext context, CardPlay cardPlay)
    {
        if (_boundAlly is null || !Owner.IsAlive || Owner.CombatState is null || CombatManager.Instance.IsOverOrEnding)
            return;
        if (cardPlay.Card.Owner.Creature != _boundAlly)
            return;

        var state = BoneMassService.State(Owner);
        if (state.SwornMasterPlaysUsedThisTurn >= PlaysPerTurnLimit)
            return;

        state.SwornMasterPlaysUsedThisTurn++;
        Flash();
        await BoneMassService.GrowAsync(context, Owner, 1, source: null);
    }

    public override decimal ModifyHpLostAfterOstyLate(Creature target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, DamagePreviewTiming timing)
    {
        if (_boundAlly is null || target != _boundAlly || !Owner.IsAlive || amount <= 0)
            return amount;
        if (!BoneMassService.IsEnemyAttack(target, props, dealer))
            return amount;

        int availableBone = BoneMassService.Current(Owner);
        if (availableBone <= 0)
            return amount;

        int cover = (int)Math.Min(availableBone, decimal.Floor(amount));
        if (cover <= 0)
            return amount;

        if (timing == DamagePreviewTiming.None && !DamagePreviewPatch.IsActive)
            _pendingCover = cover;

        return amount - cover;
    }

    public override async Task AfterModifyingHpLostAfterOsty()
    {
        int cover = _pendingCover;
        _pendingCover = 0;
        if (cover <= 0 || !Owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        Flash();
        if (Owner.GetPower<BoneMassPower>() is { } bonePower)
            await BoneMassService.LoseToAttackAsync(bonePower, cover);
        if (Owner.IsAlive && !CombatManager.Instance.IsOverOrEnding &&
            Owner.GetPower<AbsoluteBoneGuardPower>() is { } guard)
        {
            await guard.RecordAttackBoneAbsorbedAsync(cover);
        }
    }
}

public sealed class CoveringBarragePower() : OstyBuff("covering_barrage")
{
    private int _upgradedCharges;

    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("TOSS")];

    internal void AddUpgradedCharges(int count) => _upgradedCharges += count;

    public override async Task AfterCardPlayed(PlayerChoiceContext context, CardPlay cardPlay)
    {
        if (Amount <= 0 || !Owner.IsAlive || Owner.Player is not { } player ||
            CombatManager.Instance.IsOverOrEnding ||
            cardPlay.Card.Owner == player || cardPlay.Card.Type != CardType.Attack)
            return;
        if (!GripTossService.CanToss(Owner) || GripTossService.Hand(player).Count >= 10)
            return;

        bool upgraded = _upgradedCharges > 0;
        if (upgraded)
            _upgradedCharges--;
        Flash();
        await PowerCmd.Decrement(this);
        if (CombatManager.Instance.IsOverOrEnding || !GripTossService.CanToss(Owner) ||
            GripTossService.Hand(player).Count >= 10)
            return;

        var created = await OstyBoneChunk.CreateInHandAsync(player, 1, upgraded: upgraded);
        if (created.FirstOrDefault() is { } chunk && !CombatManager.Instance.IsOverOrEnding &&
            GripTossService.CanToss(Owner))
        {
            await GripTossService.TossCardAsync(context, chunk);
        }
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants) =>
        side == Owner.Side && participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}

public sealed class OstyMarrowFrenzyPower : CustomPowerModel
{
    private int _appliedGain;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override string CustomPackedIconPath => "res://images/powers/strength_power.png";
    public override string CustomBigIconPath => CustomPackedIconPath;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<StrengthPower>()];

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power, decimal amount,
        Creature? applier, CardModel? cardSource)
    {
        if (power != this)
            return;
        int delta = Amount - _appliedGain;
        if (delta <= 0)
            return;
        _appliedGain = Amount;
        await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, delta, applier, cardSource);
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner))
            return;
        int loss = _appliedGain;
        _appliedGain = 0;
        Flash();
        await PowerCmd.Remove(this);
        if (loss > 0 && Owner.IsAlive)
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, -loss, Owner, null);
    }
}
