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
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyTitanPalm() : OstyCard(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy, "titan_palm")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(12),
        new ExtraDamageVar(2),
        new BoneDamageVar(static card => BoneMassService.Current(card.Owner.Creature))
            .WithMultiplier(static (card, _) => BoneMassService.Current(card.Owner.Creature)),
        Growth(8)
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("GROW"), HoverTipFactory.Static(StaticHoverTip.Fatal)];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this, play.Target);
        var target = play.Target!;
        bool fatal = target.IsMonster && !target.IsPet && target.Powers.All(power => power.ShouldOwnerDeathTriggerFatal());
        var attack = await HitCalculated(context, play);
        if (fatal && target.IsDead && attack.Results.SelectMany(hit => hit).Any(hit => hit.Receiver == target && hit.WasTargetKilled))
            await Grow(context, Number("Grow"));
    }
    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(4);
        Upgrade("Grow", 2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBoneStorm() : OstyCard(0, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies, "bone_storm")
{
    protected override bool HasEnergyCostX => true;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(6, ValueProp.Move), new DynamicVar("BonusDamage", 5)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("STRIP")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        int hits = ResolveEnergyXValue();
        for (int index = 0; index < hits; index++)
        {
            if (!Bearer.IsAlive || CombatManager.Instance.IsOverOrEnding || CombatState!.HittableEnemies.Count == 0)
                break;
            bool stripped = await Strip(context, 3);
            if (!Bearer.IsAlive || CombatManager.Instance.IsOverOrEnding || CombatState!.HittableEnemies.Count == 0)
                break;
            decimal damage = DynamicVars.Damage.BaseValue + (stripped ? Number("BonusDamage") : 0);
            await HitAll(context, play, damage);
        }
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2);
        Upgrade("BonusDamage", 2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCollapseReboot() : OstyCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self, "collapse_reboot")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Draw", 2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("STRIP"), BoneTips.For("GROW"), HoverTipFactory.ForEnergy(this)];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        int spent = await StripAll(context);
        await Energy(1);
        await Draw(context, Number("Draw"));
        if (spent > 0)
            await PowerCmd.Apply<CollapseRebootPower>(context, Bearer, spent, Bearer, this);
    }
    protected override void OnUpgrade() => Upgrade("Draw", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyAbsoluteGuard() : OstyCard(2, CardType.Skill, CardRarity.Rare, TargetType.Self, "absolute_guard")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(7)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("GROW")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await PowerCmd.Apply<AbsoluteBoneGuardPower>(context, Bearer, 1, Bearer, this);
        await Grow(context, Number("Grow"));
    }
    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
        Upgrade("Grow", 3);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyColossusForm() : OstyCard(3, CardType.Power, CardRarity.Rare, TargetType.Self, "colossus_form")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Ethereal];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Grow", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW"), BoneTips.For("BONE_MASS_POWER")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<ColossusFormPower>(context, Bearer, Number("Grow"), Bearer, this);
    }
    protected override void OnUpgrade()
    {
        RemoveKeyword(CardKeyword.Ethereal);
        Upgrade("Grow", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyUnbrokenFrame() : OstyCard(2, CardType.Power, CardRarity.Rare, TargetType.Self, "unbroken_frame")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("COLLAPSE"), BoneTips.For("GROW"), HoverTipFactory.ForEnergy(this)];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<UnbrokenFramePower>(context, Bearer, 1, Bearer, this);
    }
    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}
