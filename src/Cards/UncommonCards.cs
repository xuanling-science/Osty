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
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBoneShards() : OstyCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, "bone_shards")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(6),
        new ExtraDamageVar(1),
        new BoneDamageVar(static card => BonusDamage(card))
            .WithMultiplier(static (card, _) => BonusDamage(card)),
        new DynamicVar("CollapseBonus", 5),
        new DynamicVar("Weak", 1)
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("COLLAPSE"), HoverTipFactory.FromPower<WeakPower>()];
    private protected override bool IsConditionalEffectActive => CombatState is not null && Bone > 0;

    private static int BonusDamage(CardModel card)
    {
        int bone = BoneMassService.Current(card.Owner.Creature);
        return bone + (bone > 0 ? card.DynamicVars["CollapseBonus"].IntValue : 0);
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        int spent = await StripAll(context);
        decimal damage = DynamicVars.CalculationBase.BaseValue + spent + (spent > 0 ? Number("CollapseBonus") : 0);
        await HitAll(context, play, damage);
        if (!Bearer.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        foreach (var enemy in CombatState!.HittableEnemies.ToArray())
            await PowerCmd.Apply<WeakPower>(context, enemy, Number("Weak"), Bearer, this);
    }
    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(3);
        Upgrade("CollapseBonus", 2);
        Upgrade("Weak", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyRattle() : OstyCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, "rattle")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(5, ValueProp.Move), HitCount(static card => 1 + BoneMassService.State(card.Owner.Creature).StripsThisTurn)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("STRIP")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return Attack(play, DynamicVars.Damage.BaseValue).WithHitCount(1 + BoneMassService.State(Bearer).StripsThisTurn)
            .Targeting(play.Target!).Execute(context);
    }
    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2);
}

// Keep the model ID for runs that already contain the retired card.
[Pool(typeof(TokenCardPool))]
public sealed class OstyProtector() : OstyCard(2, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, "protector",
    showInCardLibrary: false)
{
    public override CardPoolModel Pool => ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<RibwrightCardPool>();
    public override string CustomPortraitPath => "res://Osty/portraits/protector.tres";
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(10),
        new ExtraDamageVar(1),
        new BoneDamageVar(static card => HighestBone(card))
            .WithMultiplier(static (card, _) => HighestBone(card))
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return HitCalculated(context, play);
    }
    protected override void OnUpgrade() => DynamicVars.CalculationBase.UpgradeValueBy(4);
    private static int HighestBone(CardModel card) => BoneMassService.ActiveState(card.Owner.Creature)?.MaxBoneMassThisCombat ?? 0;
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyRightHand() : OstyCard(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy, "osty_forged_palm",
    fallbackPortrait: "right_hand")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(10, ValueProp.Move), new DynamicVar("Growth", 5)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];

    internal void OnReturnedFromDiscardByGrowth()
    {
        DynamicVars.Damage.BaseValue += Number("Growth");
    }

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this, play.Target);
        return Hit(context, play);
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(4);
        Upgrade("Growth", 2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstySacrifice() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "sacrifice", useOfficialArt: true)
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(4, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("STRIP")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        int spent = await StripAll(context);
        await Block(play, Number("Block") + 2 * spent);
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2);
        AddKeyword(CardKeyword.Retain);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyReanimate() : OstyCard(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "reanimate", useOfficialArt: true)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(12)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return Grow(context, Number("Grow"));
    }
    protected override void OnUpgrade() => Upgrade("Grow", 4);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyMarrowDouble() : OstyCard(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "marrow_double")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return BoneMassService.GrowAsync(context, Bearer, Bone);
    }
    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyEmergencyRebuild() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "osty_emergency_rebuild",
    fallbackPortrait: "emergency_rebuild")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(6),
        new CalculationExtraVar(1),
        new CalculatedBlockVar(ValueProp.Move).WithMultiplier(static (card, _) => GripTossService.TossesThisCombat(card.Owner.Creature))
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return CreatureCmd.GainBlock(Bearer, DynamicVars.CalculatedBlock.Calculate(null), DynamicVars.CalculatedBlock.Props, play);
    }
    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(2);
        DynamicVars.CalculationExtra.UpgradeValueBy(1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstySeverFinger() : OstyCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "sever_finger")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Draw", 2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("STRIP"), HoverTipFactory.ForEnergy(this)];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        if (await Strip(context, 5))
        {
            await Energy(2);
            await Draw(context, Number("Draw"));
        }
    }
    protected override void OnUpgrade() => Upgrade("Draw", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCalcify() : OstyCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, "calcify")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Calcify", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("CALCIFY_POWER")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<Powers.CalcifyPower>(context, Bearer, Number("Calcify"), Bearer, this);
    }
    protected override void OnUpgrade() => Upgrade("Calcify", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyNecroMastery() : OstyCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, "necro_mastery", useOfficialArt: true)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("GROW")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await PowerCmd.Apply<NecroMasteryOstyPower>(context, Bearer, 1, Bearer, this);
        if (IsUpgraded)
            await Grow(context, Number("Grow"));
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyOssifiedArmor() : OstyCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, "ossified_armor")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("LowBlock", 5), new DynamicVar("HighBlock", 10)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var power = await PowerCmd.Apply<OssifiedArmorPower>(context, Bearer, Number("LowBlock"), Bearer, this);
        power?.AddThresholdBonus(Number("HighBlock") - Number("LowBlock"));
    }
    protected override void OnUpgrade()
    {
        Upgrade("LowBlock", 2);
        Upgrade("HighBlock", 4);
    }
}
