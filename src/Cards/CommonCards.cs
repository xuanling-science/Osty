using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.CardSelection;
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
public sealed class OstyFetch() : OstyCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, "fetch", useOfficialArt: true)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(7, ValueProp.Move), new DynamicVar("Draw", 1)];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        bool first = BoneMassService.State(Bearer).IsFirstFetch();
        await Hit(context, play);
        if (first && Bearer.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await Draw(context, Number("Draw"));
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3);
        Upgrade("Draw", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyHighFive() : OstyCard(1, CardType.Attack, CardRarity.Common, TargetType.AllEnemies, "high_five", useOfficialArt: true)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(5, ValueProp.Move), new DynamicVar("Vulnerable", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<VulnerablePower>()];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await HitAll(context, play, DynamicVars.Damage.BaseValue);
        if (!Bearer.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        foreach (var enemy in CombatState!.HittableEnemies.ToArray())
            await PowerCmd.Apply<VulnerablePower>(context, enemy, Number("Vulnerable"), Bearer, this);
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3);
        Upgrade("Vulnerable", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstySnap() : OstyCard(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy, "osty_bone_snap",
    fallbackPortrait: "res://images/packed/card_portraits/necrobinder/snap.png")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(26, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (!ReferenceEquals(card, this) || CombatState is null)
            return false;
        int tossed = GripTossService.TossesThisTurn(Owner.Creature);
        if (tossed <= 0)
            return false;
        modifiedCost = Math.Max(0m, originalCost - tossed);
        return true;
    }

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this, play.Target);
        return Hit(context, play);
    }
    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(8);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyFlatten() : OstyCard(2, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, "flatten", useOfficialArt: true)
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(14, ValueProp.Move), new DynamicVar("Weak", 1), new DynamicVar("Threshold", 10)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER"), HoverTipFactory.FromPower<WeakPower>()];
    private protected override bool IsConditionalEffectActive => CombatState is not null && Bone >= Number("Threshold");

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (!ReferenceEquals(card, this) || !IsConditionalEffectActive)
            return false;

        modifiedCost = 0;
        return true;
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Hit(context, play);
        if (play.Target is { IsAlive: true })
            await PowerCmd.Apply<WeakPower>(context, play.Target, Number("Weak"), Bearer, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(4);
        Upgrade("Weak", 1);
        Upgrade("Threshold", -2);
    }
}

// Keep the model ID for runs that already contain the retired card.
[Pool(typeof(TokenCardPool))]
public sealed class OstyBoneToss() : OstyCard(1, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy, "bone_toss",
    showInCardLibrary: false)
{
    public override CardPoolModel Pool => ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<RibwrightCardPool>();
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(6, ValueProp.Move), new DamageVar("SecondDamage", 7, ValueProp.Move), new DynamicVar("Strip", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("STRIP")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Hit(context, play);
        if (play.Target is { IsAlive: true } && Bearer.IsAlive && !CombatManager.Instance.IsOverOrEnding &&
            await Strip(context, Number("Strip")) && play.Target.IsAlive && Bearer.IsAlive &&
            !CombatManager.Instance.IsOverOrEnding)
            await Attack(play, Number("SecondDamage")).Targeting(play.Target).Execute(context);
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2);
        Upgrade("SecondDamage", 3);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyKnuckleTap() : OstyCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, "knuckle_tap")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(4, ValueProp.Move), new DynamicVar("Strip", 3)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("STRIP")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        bool stripped = await Strip(context, Number("Strip"));
        await Attack(play, DynamicVars.Damage.BaseValue).WithHitCount(stripped ? 3 : 2).Targeting(play.Target!).Execute(context);
    }
    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstySicEm() : OstyCard(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy, "osty_chain_maul",
    fallbackPortrait: "res://images/packed/card_portraits/necrobinder/sic_em.png")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(8, ValueProp.Move), Growth(2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this, play.Target);
        var attack = await Attack(play, DynamicVars.Damage.BaseValue).WithHitCount(3).Targeting(play.Target!).Execute(context);
        int unblockedHits = attack.Results.SelectMany(h => h).Count(h => h.UnblockedDamage > 0);
        for (int i = 0; i < unblockedHits; i++)
        {
            if (CombatManager.Instance.IsOverOrEnding || !Bearer.IsAlive)
                break;
            await Grow(context, Number("Grow"));
        }
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3);
        Upgrade("Grow", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyPullAggro() : OstyCard(1, CardType.Skill, CardRarity.Common, TargetType.Self, "pull_aggro", useOfficialArt: true)
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(4, ValueProp.Move), Growth(3)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Block(play);
        await Grow(context, Number("Grow"));
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2);
        Upgrade("Grow", 2);
    }
}

// Keep the model ID for runs that already contain the retired card.
[Pool(typeof(TokenCardPool))]
public sealed class OstySpur() : OstyCard(1, CardType.Skill, CardRarity.Token, TargetType.Self, "spur",
    useOfficialArt: true, showInCardLibrary: false)
{
    public override CardPoolModel Pool => ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<RibwrightCardPool>();
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(6)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return Grow(context, Number("Grow"));
    }
    protected override void OnUpgrade() => Upgrade("Grow", 3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyShellReinforce() : OstyCard(1, CardType.Skill, CardRarity.Common, TargetType.Self, "shell_reinforce")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(5, ValueProp.Move), new BlockVar("ExtraBlock", 4, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER")];
    private int BoneThreshold =>
        CombatState is not null && BoneMassService.ActiveState(Bearer)?.PlayedUnleashOrRampageThisTurn == true ? 4 : 8;
    private protected override bool IsConditionalEffectActive => CombatState is not null && Bone >= BoneThreshold;
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Block(play);
        if (Bone >= BoneThreshold)
            await Block(play, Number("ExtraBlock"));
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2);
        Upgrade("ExtraBlock", 2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyStripDraw() : OstyCard(0, CardType.Skill, CardRarity.Common, TargetType.Self, "strip_draw")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Strip", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("STRIP")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        if (await Strip(context, Number("Strip")) && Bearer.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await Draw(context, 2);
    }
    protected override void OnUpgrade() => Upgrade("Strip", -1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBoneBattery() : OstyCard(0, CardType.Skill, CardRarity.Common, TargetType.Self, "bone_battery")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Strip", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("STRIP"), HoverTipFactory.ForEnergy(this)];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        if (await Strip(context, Number("Strip")))
            await Energy(1);
    }
    protected override void OnUpgrade() => Upgrade("Strip", -1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyIntimidatingWave() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy, "intimidating_wave")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Weak", 2), new DynamicVar("StrengthLoss", 2), Growth(3)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("GROW"), HoverTipFactory.FromPower<WeakPower>(), HoverTipFactory.FromPower<StrengthPower>()];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await PowerCmd.Apply<WeakPower>(context, play.Target!, Number("Weak"), Bearer, this);
        await PowerCmd.Apply<OstyTempStrengthDownPower>(context, play.Target!, Number("StrengthLoss"), Bearer, this);
        await Grow(context, Number("Grow"));
    }
    protected override void OnUpgrade()
    {
        Upgrade("StrengthLoss", 1);
        Upgrade("Grow", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyScavengeBone() : OstyCard(1, CardType.Skill, CardRarity.Common, TargetType.Self, "scavenge_bone")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(6, ValueProp.Move), Growth(4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];
    private protected override bool IsConditionalEffectActive =>
        CombatState is not null && IsMutable && BoneMassService.ActiveState(Bearer)?.LostBoneThisTurn == true;
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Block(play);
        if (IsConditionalEffectActive)
            await Grow(context, Number("Grow"));
    }
    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2);
        Upgrade("Grow", 2);
    }
}
