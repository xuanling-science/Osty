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
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBorrowedWallPunch() : OstyCard(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy,
    "osty_borrowed_wall_punch", fallbackPortrait: "titan_palm")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(12),
        new ExtraDamageVar(1),
        new BoneDamageVar(static card => AllyBlockHalf(card))
            .WithMultiplier(static (card, _) => AllyBlockHalf(card))
    ];

    private static int AllyBlockHalf(CardModel card)
    {
        var owner = card.Owner.Creature;
        if (owner.CombatState is not { } combat || !CombatManager.Instance.IsInProgress)
            return 0;
        return combat.PlayerCreatures.Where(c => c != owner && c.IsAlive).Sum(c => c.Block) / 2;
    }

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play) => HitCalculated(context, play);

    protected override void OnUpgrade() => DynamicVars.CalculationBase.UpgradeValueBy(4);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyLendAHand() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.AnyAlly,
    "osty_lend_a_hand", fallbackPortrait: "osty_hold_on")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(6, ValueProp.Move), new DynamicVar("Cards", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromKeyword(CardKeyword.Retain)];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        ArgumentNullException.ThrowIfNull(play.Target, "play.Target");
        await CreatureCmd.GainBlock(play.Target, DynamicVars.Block, play);
        if (CombatManager.Instance.IsOverOrEnding || play.Target.Player is not { } ally)
            return;

        int max = Math.Min(Number("Cards"), PileType.Hand.GetPile(ally).Cards.Count);
        if (max <= 0)
            return;

        var prefs = new CardSelectorPrefs(new LocString("gameplay_ui", "OSTY-SELECT_RETAIN"), 0, max);
        var selected = await CardSelectCmd.FromHand(context, ally, prefs, null, this);
        foreach (var card in selected)
            card.AddKeyword(CardKeyword.Retain);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(3);
        Upgrade("Cards", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyJointGuarantor() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.AnyAlly,
    "osty_joint_guarantor", fallbackPortrait: "osty_sign_bone_pact")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Energy", 1), new DynamicVar("Draw", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.ForEnergy(this), HoverTipFactory.FromCard<OstyBoneDebt>()];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        ArgumentNullException.ThrowIfNull(play.Target, "play.Target");
        if (play.Target.Player is { } ally)
        {
            await PlayerCmd.GainEnergy(Number("Energy"), ally);
            if (!CombatManager.Instance.IsOverOrEnding)
                await CardPileCmd.Draw(context, Number("Draw"), ally);
        }
        if (!CombatManager.Instance.IsOverOrEnding)
            await OstyBoneDebt.CreateInHandAsync(Owner, 1);
    }

    protected override void OnUpgrade() => Upgrade("Energy", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCoveringBarrage() : OstyCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self,
    "osty_covering_barrage", fallbackPortrait: "osty_rain_of_knuckles")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Charges", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        var power = await PowerCmd.Apply<CoveringBarragePower>(context, Bearer, Number("Charges"), Bearer, this);
        if (IsUpgraded)
            power?.AddUpgradedCharges(Number("Charges"));
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
        Upgrade("Charges", 2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstySharedMarrow() : OstyCard(2, CardType.Power, CardRarity.Rare, TargetType.Self,
    "osty_shared_marrow", fallbackPortrait: "calcify")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("GROW"), BoneTips.For("BONE_MASS_POWER")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play) =>
        PowerCmd.Apply<SharedMarrowPower>(context, Bearer, 1, Bearer, this);

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}
