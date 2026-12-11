using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Mechanics;

namespace Osty.Powers;

public abstract class OstyBuff(string? icon = null, string? fallbackIcon = null) : CustomPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override string CustomPackedIconPath => ResolveIconPath(icon, fallbackIcon);
    public override string CustomBigIconPath => CustomPackedIconPath;

    protected static string ResolveIconPath(string? iconName, string? fallbackName = null)
    {
        if (!string.IsNullOrEmpty(iconName))
        {
            string primary = $"res://Osty/items/{iconName}.res";
            if (Godot.ResourceLoader.Exists(primary))
                return primary;
        }
        if (!string.IsNullOrEmpty(fallbackName))
        {
            string secondary = $"res://Osty/items/{fallbackName}.res";
            if (Godot.ResourceLoader.Exists(secondary))
                return secondary;
        }
        return "res://images/powers/plating_power.png";
    }

    internal void ShowTrigger() => Flash();
}

public sealed class CalcifyPower() : OstyBuff("calcify");

public sealed class NecroMasteryOstyPower() : OstyBuff("necro_mastery");

public sealed class UnbrokenFramePower() : OstyBuff("unbroken_frame");

public sealed class SicEmOstyPower() : OstyBuff("sic_em_osty")
{
    public override async Task AfterDamageGiven(PlayerChoiceContext context, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        if (dealer != Owner || target.Side == Owner.Side || result.UnblockedDamage <= 0 ||
            (props & (ValueProp.Move | ValueProp.Unpowered)) != ValueProp.Move)
            return;

        Flash();
        await BoneMassService.GrowAsync(context, Owner, Amount);
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants) =>
        side == Owner.Side ? PowerCmd.Remove(this) : Task.CompletedTask;
}

public sealed class OssifiedArmorPower() : OstyBuff("ossified_armor")
{
    private int _thresholdBonus;
    internal void AddThresholdBonus(int bonus) => _thresholdBonus += bonus;

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != Owner.Side || !Owner.IsAlive)
            return;
        if (Owner.Player is { } player && GripTossService.ExistingState(Owner) is { } gripState)
            await GripTossService.FinishTurnAsync(context, player, gripState);
        int bone = BoneMassService.Current(Owner);
        if (bone > 0 && Owner.IsAlive)
        {
            Flash();
            await CreatureCmd.GainBlock(Owner, Amount + (bone >= 12 ? _thresholdBonus : 0), ValueProp.Unpowered, null);
        }
    }
}

public sealed class AbsoluteBoneGuardPower() : OstyBuff("absolute_bone_guard")
{
    private bool _drawTriggeredThisTurn;
    private int _pendingRefundNextTurn;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Refund", 0)];

    internal async Task RecordAttackBoneAbsorbedAsync(int absorbed)
    {
        if (absorbed <= 0 || !Owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        _pendingRefundNextTurn += absorbed;
        DynamicVars["Refund"].BaseValue = _pendingRefundNextTurn;
        Flash();

        if (!_drawTriggeredThisTurn)
        {
            _drawTriggeredThisTurn = true;
            await PowerCmd.Apply<DrawCardsNextTurnPower>(new ThrowingPlayerChoiceContext(), Owner, 1, Owner, null);
        }
    }

    public override async Task BeforeSideTurnStart(PlayerChoiceContext context, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side != Owner.Side || !participants.Contains(Owner))
            return;

        int refund = _pendingRefundNextTurn;
        _pendingRefundNextTurn = 0;
        DynamicVars["Refund"].BaseValue = 0;
        _drawTriggeredThisTurn = false;

        if (refund > 0 && Owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
        {
            Flash();
            await BoneMassService.GrowAsync(context, Owner, refund, source: null);
        }

        if (Owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await PowerCmd.Decrement(this);
    }
}

public sealed class CollapseRebootPower() : OstyBuff("collapse_reboot")
{
    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
    {
        if (player.Creature != Owner || !Owner.IsAlive)
            return;

        int amount = Amount;
        Flash();
        await PowerCmd.Remove(this);
        await BoneMassService.GrowAsync(context, player.Creature, amount);
    }
}

public sealed class ColossusFormPower() : OstyBuff("colossus_form")
{
    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
    {
        if (player.Creature != Owner || !Owner.IsAlive)
            return;

        Flash();
        await BoneMassService.GrowAsync(context, Owner, Amount);
    }

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? cardSource, CardPlay? cardPlay) =>
        dealer == Owner && cardSource?.Type == CardType.Attack &&
        (props & (ValueProp.Move | ValueProp.Unpowered)) == ValueProp.Move
            ? Math.Floor(BoneMassService.Current(Owner) / 2m) : 0m;
}

public sealed class OstyTempStrengthDownPower : CustomPowerModel
{
    private int _appliedLoss;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override string CustomPackedIconPath => "res://images/powers/strength_power.png";
    public override string CustomBigIconPath => CustomPackedIconPath;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<StrengthPower>()];

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power, decimal amount,
        Creature? applier, CardModel? cardSource)
    {
        if (power != this)
            return;
        int delta = Amount - _appliedLoss;
        if (delta <= 0)
            return;
        _appliedLoss = Amount;
        await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, -delta, applier, cardSource);
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner))
            return;
        int restore = _appliedLoss;
        _appliedLoss = 0;
        Flash();
        await PowerCmd.Remove(this);
        if (restore > 0 && Owner.IsAlive)
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, restore, Owner, null);
    }
}
