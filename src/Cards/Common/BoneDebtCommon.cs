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

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstySignBonePact() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_sign_bone_pact", fallbackPortrait: "scavenge_bone")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Loans", 2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<OstyBoneLoan>()];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return OstyBoneLoan.CreateInHandAsync(Owner, Number("Loans"));
    }

    protected override void OnUpgrade() => Upgrade("Loans", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyAdvanceMarrow() : OstyCard(1, CardType.Skill, CardRarity.Common, TargetType.Self,
    "osty_advance_marrow", fallbackPortrait: "bone_battery")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(5)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("GROW"), HoverTipFactory.FromCard<OstyBoneLoan>()];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Grow(context, Number("Grow"));
        await OstyBoneLoan.CreateInHandAsync(Owner, 1);
    }

    protected override void OnUpgrade() => Upgrade("Grow", 3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCreditAmmo() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_credit_ammo", fallbackPortrait: "osty_mold_chunk")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneLoan>(), HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("GRIP")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await OstyBoneLoan.CreateInHandAsync(Owner, 1);
        if ((await OstyBoneChunk.CreateInHandAsync(Owner, 1, IsUpgraded)).FirstOrDefault() is { } chunk)
            await GripTossService.GripAsync(context, chunk);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyDebtCollectJab() : OstyCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy,
    "osty_debt_collect_jab", fallbackPortrait: "starter_poke")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(6, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<OstyBoneLoan>()];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Hit(context, play);
        if (!CombatManager.Instance.IsOverOrEnding)
            await OstyBoneLoan.CreateInHandAsync(Owner, 1);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyDefaultStrike() : OstyCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy,
    "osty_default_strike", fallbackPortrait: "bone_toss")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(7),
        new ExtraDamageVar(6),
        new BoneDamageVar(static card => BoneDebtService.DefaultsThisCombat(card.Owner.Creature) > 0 ? 1 : 0)
            .WithMultiplier(static (card, _) => BoneDebtService.DefaultsThisCombat(card.Owner.Creature) > 0 ? 1 : 0),
        new DynamicVar("Vulnerable", 1)
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneLoan>(), HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("DEFAULT"), HoverTipFactory.FromPower<VulnerablePower>()];
    private protected override bool IsConditionalEffectActive =>
        CombatState is not null && BoneDebtService.DefaultsThisCombat(Bearer) > 0;

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        bool defaulted = BoneDebtService.DefaultsThisCombat(Bearer) > 0;
        bool hasDebt = BoneDebtService.HandDebts(Owner).Length > 0;
        await HitCalculated(context, play);
        if (defaulted && play.Target is { IsAlive: true } && !CombatManager.Instance.IsOverOrEnding)
            await PowerCmd.Apply<VulnerablePower>(context, play.Target, Number("Vulnerable"), Bearer, this);
        if (!hasDebt && !CombatManager.Instance.IsOverOrEnding)
            await OstyBoneLoan.CreateInHandAsync(Owner, 1);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(3);
        DynamicVars.ExtraDamage.UpgradeValueBy(3);
    }
}
