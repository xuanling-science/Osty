using System;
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

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyMyriadEcho() : OstyCard(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy,
    "osty_myriad_echo", fallbackPortrait: "rattle")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(5, ValueProp.Move),
        HitCount(static card => 1 + (GripTossService.ExistingState(card.Owner.Creature)?.TossesThisCombat ?? 0))
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        int hits = 1 + (GripTossService.ExistingState(Bearer)?.TossesThisCombat ?? 0);
        return Attack(play, DynamicVars.Damage.BaseValue).WithHitCount(hits).Targeting(play.Target!).Execute(context);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyTerminalCollapse() : OstyCard(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy,
    "osty_terminal_collapse", fallbackPortrait: "titan_palm")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(7, ValueProp.Move),
        HitCount(static card => 1
            + (BoneMassService.ActiveState(card.Owner.Creature)?.CollapsesThisCombat ?? 0)
            + (BoneMassService.Current(card.Owner.Creature) > 0 ? 1 : 0))
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("COLLAPSE")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await StripAll(context);
        if (CombatManager.Instance.IsOverOrEnding || play.Target is not { IsAlive: true })
            return;
        int hits = 1 + BoneMassService.State(Bearer).CollapsesThisCombat;
        await Attack(play, DynamicVars.Damage.BaseValue).WithHitCount(hits).Targeting(play.Target).Execute(context);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyTombColossus() : OstyCard(-1, CardType.Attack, CardRarity.Rare, TargetType.None,
    "osty_tomb_colossus", fallbackPortrait: "colossus_form"), ITossBehaviorCard
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Unplayable];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Bonus", 14), new DynamicVar("Growth", 6)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    bool ITossBehaviorCard.ForceAllEnemiesOnToss => true;
    int ITossBehaviorCard.ExtraTossDamage => Number("Bonus");

    Task ITossBehaviorCard.OnAfterTossedAsync(TossResolutionContext context)
    {
        GripTossService.Coat(this, Number("Growth"));
        return Task.CompletedTask;
    }

    protected override void OnUpgrade()
    {
        Upgrade("Bonus", 6);
        Upgrade("Growth", 2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyOssuaryTide() : OstyCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self,
    "osty_ossuary_tide", fallbackPortrait: "osty_mold_chunk")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Chunks", 2), new DynamicVar("Bonus", 5)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("GRIP"), BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        GripTossService.State(Bearer).GlobalBoneChunkTossBonus += Number("Bonus");
        var gained = new List<CardModel>();
        int space = Math.Max(0, 10 - GripTossService.Hand(Owner).Count);
        int createCount = Math.Min(Number("Chunks"), space);
        if (createCount > 0 && !CombatManager.Instance.IsOverOrEnding)
            gained.AddRange(await OstyBoneChunk.CreateInHandAsync(Owner, createCount, upgraded: IsUpgraded));

        var exhaustedChunks = PileType.Exhaust.GetPile(Owner).Cards.OfType<OstyBoneChunk>().ToArray();
        foreach (var chunk in exhaustedChunks)
        {
            if (GripTossService.Hand(Owner).Count >= 10 || CombatManager.Instance.IsOverOrEnding)
                break;
            await CardPileCmd.Add(chunk, PileType.Hand);
            gained.Add(chunk);
        }

        foreach (var chunk in gained)
        {
            if (CombatManager.Instance.IsOverOrEnding || !Bearer.IsAlive ||
                GripTossService.State(Bearer).FreeSlots <= 0)
                break;
            if (chunk.Pile?.Type == PileType.Hand && !GripTossService.IsGripped(chunk))
                await GripTossService.GripAsync(context, chunk);
        }
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
        Upgrade("Bonus", 3);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCreditReplica() : GripTossCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self,
    "osty_credit_replica", fallbackPortrait: "osty_sign_bone_pact")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromKeyword(CardKeyword.Exhaust), HoverTipFactory.FromCard<OstyBoneDebt>()];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        var selected = await SelectHandAsync(context, "SELECT_REPLICA", filter: card => card is not OstyBoneCocoon);
        global::Osty.Visuals.OstyCardMotion.Play(this);
        if (selected.FirstOrDefault() is { } source && !CombatManager.Instance.IsOverOrEnding)
        {
            var clone = source.CreateClone();
            clone.AddKeyword(CardKeyword.Exhaust);
            clone.SetToFreeThisTurn();
            int coat = GripTossService.CoatBonus(source);
            if (coat > 0)
                GripTossService.Coat(clone, coat);
            await CardPileCmd.AddGeneratedCardToCombat(clone, PileType.Hand, Owner);
        }
        if (!CombatManager.Instance.IsOverOrEnding)
            await OstyBoneDebt.CreateInHandAsync(Owner, 1);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyMarrowFrenzy() : OstyCard(0, CardType.Skill, CardRarity.Rare, TargetType.Self,
    "osty_marrow_frenzy", fallbackPortrait: "collapse_reboot")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Threshold", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("COLLAPSE"), HoverTipFactory.ForEnergy(this)];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        int spent = await StripAll(context);
        int procs = spent / Number("Threshold");
        if (procs > 0 && !CombatManager.Instance.IsOverOrEnding)
        {
            await Energy(procs);
            if (!CombatManager.Instance.IsOverOrEnding)
                await Draw(context, procs);
        }
    }

    protected override void OnUpgrade() => Upgrade("Threshold", -1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyPowerPitch() : OstyCard(2, CardType.Power, CardRarity.Rare, TargetType.Self,
    "osty_power_pitch", fallbackPortrait: "osty_throw_whole_arm")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP"), BoneTips.For("TOSS")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<PowerPitchPower>(context, Bearer, 1, Bearer, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyFullGrasp() : OstyCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self,
    "osty_full_grasp", fallbackPortrait: "osty_warm_palm_bone")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Cap", 1), new DynamicVar("Threshold", 3), new DynamicVar("Draw", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        if (Bearer.CombatState is not null)
            GripTossService.Expand(Bearer, Number("Cap"));
        var power = await PowerCmd.Apply<FullGraspPower>(context, Bearer, Number("Draw"), Bearer, this);
        power?.RegisterThreshold(Number("Threshold"));
    }

    protected override void OnUpgrade() => Upgrade("Threshold", -1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyDebtShiftAura() : OstyCard(2, CardType.Power, CardRarity.Rare, TargetType.Self,
    "osty_debt_shift_aura", fallbackPortrait: "osty_usury_backlash")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("DEFAULT"), HoverTipFactory.FromPower<VulnerablePower>()];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<DebtShiftAuraPower>(context, Bearer, 1, Bearer, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyOssifyExcess() : OstyCard(2, CardType.Power, CardRarity.Rare, TargetType.Self,
    "osty_ossify_excess", fallbackPortrait: "ossified_armor")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Percent", 50)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        int current = Bearer.GetPowerAmount<OssifyExcessPower>();
        int add = Math.Max(0, Math.Min(100, current + Number("Percent")) - current);
        if (add > 0)
            await PowerCmd.Apply<OssifyExcessPower>(context, Bearer, add, Bearer, this);
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
        Upgrade("Percent", 25);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyStripToAmmo() : OstyCard(1, CardType.Power, CardRarity.Rare, TargetType.Self,
    "osty_strip_to_ammo", fallbackPortrait: "osty_mold_chunk")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Threshold", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("BONE_MASS_POWER"), HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("GRIP")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var power = await PowerCmd.Apply<StripToAmmoPower>(context, Bearer, 1, Bearer, this);
        power?.RegisterThreshold(Number("Threshold"));
    }

    protected override void OnUpgrade() => Upgrade("Threshold", -1);
}
