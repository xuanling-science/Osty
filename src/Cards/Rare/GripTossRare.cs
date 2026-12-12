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
using Osty.Visuals;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyFiveFingerBarrage() : GripTossCard(2, CardType.Attack, CardRarity.Rare,
    TargetType.AllEnemies, "osty_five_finger_barrage")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Chunks", 2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("GRIP"), BoneTips.For("TOSS")];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await OstyBoneChunk.CreateInHandAsync(Owner, Number("Chunks"));
        if (!GripTossService.CanToss(Bearer))
            return;
        var projectiles = GripTossService.Hand(Owner)
            .Where(card => card is OstyBoneChunk || GripTossService.IsFingerGripped(card)).ToArray();
        await GripTossService.TossSequenceAsync(context, projectiles, interval: 0.12f);
    }

    protected override void OnUpgrade() => Upgrade("Chunks", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyThousandHandsFake() : GripTossCard(2, CardType.Power, CardRarity.Rare,
    TargetType.Self, "osty_thousand_hands_fake")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<ThousandHandsFakePower>(context, Bearer, 1, Bearer, this);
    }
    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyThrowWholeArm() : GripTossCard(2, CardType.Attack, CardRarity.Rare,
    TargetType.AnyEnemy, "osty_empty_hand", fallbackPortrait: "osty_throw_whole_arm")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Bonus", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        if (!GripTossService.CanToss(Bearer))
            return;
        var handSnapshot = GripTossService.Hand(Owner).Where(card => card != this).ToArray();
        if (handSnapshot.Length == 0)
            return;
        await GripTossService.TossSequenceWithOptionsAsync(context, handSnapshot, play.Target,
            interval: 0.10f, externalBonusDamage: Number("Bonus"));
    }

    protected override void OnUpgrade() => Upgrade("Bonus", 3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyIronGrip() : GripTossCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self, "osty_iron_grip")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await PowerCmd.Apply<IronGripTurnPower>(context, Bearer, 1, Bearer, this);
        if (IsUpgraded)
            await Draw(context, 1);
    }
}
