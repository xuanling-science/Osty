using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;
using Osty.Visuals;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyStripToRepay() : OstyCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_strip_to_repay", fallbackPortrait: "strip_draw")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Strip", 3), new DynamicVar("MaxDebts", 2), new BlockVar(4, ValueProp.Unpowered)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("STRIP"), HoverTipFactory.FromCard<OstyBoneDebt>()];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        if (!await Strip(context, Number("Strip")) || CombatManager.Instance.IsOverOrEnding)
            return;
        var debts = BoneDebtService.HandDebtsPrioritizingUnchained(Owner).Take(Number("MaxDebts")).ToArray();
        int cleared = 0;
        foreach (var debt in debts)
        {
            if (debt.Pile?.Type != PileType.Hand || CombatManager.Instance.IsOverOrEnding)
                continue;
            await CardCmd.Exhaust(context, debt);
            cleared++;
        }
        if (cleared > 0 && Bearer.IsAlive && !CombatManager.Instance.IsOverOrEnding)
        {
            OstyDebtSfx.ClearBurst();
            await CreatureCmd.GainBlock(Bearer, cleared * Number("Block"), ValueProp.Unpowered, null);
        }
    }

    protected override void OnUpgrade()
    {
        Upgrade("MaxDebts", 1);
        DynamicVars.Block.UpgradeValueBy(1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyShiftBlame() : OstyCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies,
    "osty_shift_blame", fallbackPortrait: "osty_catch_this")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("MaxDebts", 2), new DynamicVar("Weak", 1), new DamageVar(9, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("TOSS"), HoverTipFactory.FromCard<OstyBoneDebt>(), HoverTipFactory.FromPower<WeakPower>()];
    private protected override bool IsConditionalEffectActive =>
        CombatState is not null &&
        GripTossService.Hand(Owner).Any(c => c != this && c.Type is CardType.Status or CardType.Curse);

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var debts = BoneDebtService.HandDebtsPrioritizingUnchained(Owner);
        var otherJunk = GripTossService.Hand(Owner)
            .Where(c => c != this && c is not OstyBoneDebt && c.Type is CardType.Status or CardType.Curse);
        var targets = debts.Cast<CardModel>().Concat(otherJunk).Take(Number("MaxDebts")).ToArray();
        if (targets.Length > 0)
            await GripTossService.TossSequenceWithOptionsAsync(context, targets, waiveDebtTossPenalty: true);
        else
            await HitAll(context, play, DynamicVars.Damage.BaseValue);

        if (!CombatManager.Instance.IsOverOrEnding)
        {
            foreach (var enemy in CombatState!.HittableEnemies.ToArray())
                await PowerCmd.Apply<WeakPower>(context, enemy, Number("Weak"), Bearer, this);
        }
    }

    protected override void OnUpgrade()
    {
        Upgrade("MaxDebts", 1);
        Upgrade("Weak", 1);
        DynamicVars.Damage.UpgradeValueBy(4);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyShackleDebt() : OstyCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self,
    "osty_re_toss", fallbackPortrait: "osty_shackle_debt")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Count", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<ReTossPower>(context, Bearer, Number("Count"), Bearer, this);
    }

    protected override void OnUpgrade() => Upgrade("Count", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyDeferPayment() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_defer_payment", fallbackPortrait: "shell_reinforce")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(7, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<OstyBoneDebt>()];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Block(play);
        await PowerCmd.Apply<DeferPaymentPower>(context, Bearer, 1, Bearer, this);
        int newlyChained = BoneDebtService.ChainAllInHand(Owner);
        var state = BoneDebtService.State(Bearer);
        if (newlyChained >= 2 && !state.DeferDrawRegisteredThisTurn && !CombatManager.Instance.IsOverOrEnding)
        {
            state.DeferDrawRegisteredThisTurn = true;
            await PowerCmd.Apply<DrawCardsNextTurnPower>(context, Bearer, 1, Bearer, this);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstySettlementDay() : OstyCard(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy,
    "osty_settlement_day", fallbackPortrait: "titan_palm")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(10),
        new ExtraDamageVar(3),
        new BoneDamageVar(static card => BoneDebtService.ResolvedThisCombat(card.Owner.Creature))
            .WithMultiplier(static (card, _) => BoneDebtService.ResolvedThisCombat(card.Owner.Creature))
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<OstyBoneDebt>()];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return HitCalculated(context, play);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(4);
        DynamicVars.ExtraDamage.UpgradeValueBy(1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCreditShield() : OstyCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self,
    "osty_credit_shield", fallbackPortrait: "ossified_armor")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Block", 3)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<OstyBoneLoan>()];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<CreditShieldPower>(context, Bearer, Number("Block"), Bearer, this);
    }

    protected override void OnUpgrade() => Upgrade("Block", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyUsuryBacklash() : OstyCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self,
    "osty_usury_backlash", fallbackPortrait: "calcify")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Damage", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("DEFAULT")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<UsuryBacklashPower>(context, Bearer, Number("Damage"), Bearer, this);
    }

    protected override void OnUpgrade() => Upgrade("Damage", 2);
}
