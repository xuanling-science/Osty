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
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyQuickSplint() : OstyCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_quick_splint", fallbackPortrait: "emergency_rebuild")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [Growth(2), Growth("ZeroGrow", 4), new BlockVar(2, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("GROW"), BoneTips.For("BONE_MASS_POWER")];
    private protected override bool IsConditionalEffectActive =>
        CombatState is not null && Bone == 0 &&
        BoneMassService.ActiveState(Bearer)?.QuickSplintZeroBonusUsedThisTurn != true;

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var state = BoneMassService.State(Bearer);
        if (Bone == 0 && !state.QuickSplintZeroBonusUsedThisTurn)
        {
            state.QuickSplintZeroBonusUsedThisTurn = true;
            await Grow(context, Number("ZeroGrow"));
            if (!CombatManager.Instance.IsOverOrEnding)
                await Block(play);
            if (!CombatManager.Instance.IsOverOrEnding)
                await Draw(context, 1);
        }
        else
        {
            await Grow(context, Number("Grow"));
        }
    }

    protected override void OnUpgrade()
    {
        Upgrade("Grow", 1);
        Upgrade("ZeroGrow", 2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBoneBrace() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_bone_brace", fallbackPortrait: "shell_reinforce")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(6),
        new CalculationExtraVar(3),
        new CalculatedBlockVar(ValueProp.Move).WithMultiplier(static (card, _) => AttackCountInHand(card))
    ];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<OstyBoneChunk>()];

    private static int AttackCountInHand(CardModel card)
    {
        if (card.CombatState is null || !CombatManager.Instance.IsInProgress)
            return 0;
        var hand = GripTossService.Hand(card.Owner);
        int attacks = hand.Count(c => c != card && c.Type == CardType.Attack);
        int chunks = Math.Min(2, hand.Count(c => c != card && c is OstyBoneChunk));
        return attacks + chunks;
    }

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
public sealed class OstyFlickParry() : GripTossCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_flick_parry", fallbackPortrait: "osty_casual_toss")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(6, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Block(play);
        if (!GripTossService.CanToss(Bearer) || CombatManager.Instance.IsOverOrEnding)
            return;
        var selected = await SelectHandAsync(context, "SELECT_TOSS");
        if (selected.FirstOrDefault() is not { } card)
            return;
        CardType tossType = GripTossService.TossType(card);
        if (!await GripTossService.TossCardAsync(context, card) || CombatManager.Instance.IsOverOrEnding)
            return;
        if (tossType == CardType.Attack)
            await Block(play);
        else if (tossType == CardType.Skill)
            await Draw(context, 1);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(2);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyEmberBetweenFingers() : OstyCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self,
    "osty_ember_between_fingers", fallbackPortrait: "osty_ghostflame_coat")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Bonus", 3)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP"), BoneTips.For("TOSS")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<EmberBetweenFingersPower>(context, Bearer, Number("Bonus"), Bearer, this);
    }

    protected override void OnUpgrade() => Upgrade("Bonus", 2);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyShatterSplash() : OstyCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self,
    "osty_shatter_splash", fallbackPortrait: "bone_shards")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Damage", 10)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("COLLAPSE")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<ShatterSplashPower>(context, Bearer, Number("Damage"), Bearer, this);
    }

    protected override void OnUpgrade() => Upgrade("Damage", 4);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyQuickReload() : OstyCard(2, CardType.Power, CardRarity.Rare, TargetType.Self,
    "osty_poised_toss", fallbackPortrait: "osty_quick_reload")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<QuickReloadPower>(context, Bearer, 1, Bearer, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}
