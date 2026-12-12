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
public sealed class OstyHoldTight() : GripTossCard(1, CardType.Skill, CardRarity.Common, TargetType.Self, "osty_hold_tight")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(5, ValueProp.Move), new DynamicVar("Grip", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Block(play);
        await SelectAndGripAsync(context, Number("Grip"), optional: true);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(3);
        Upgrade("Grip", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCasualToss() : GripTossCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, "osty_casual_toss")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(4, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Hit(context, play);
        await SelectAndTossAsync(context, play.Target);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyMoldChunk() : GripTossCard(1, CardType.Skill, CardRarity.Common, TargetType.Self, "osty_mold_chunk")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("GROW"), BoneTips.For("GRIP"), HoverTipFactory.FromCard<OstyBoneChunk>()];
    private protected override bool IsConditionalEffectActive =>
        CombatState is not null && !GripTossService.State(Bearer).MoldChunkDrewThisCombat;

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Grow(context, Number("Grow"));
        if ((await OstyBoneChunk.CreateInHandAsync(Owner, 1, IsUpgraded)).FirstOrDefault() is { } chunk)
            await GripTossService.GripAsync(context, chunk);
        var state = GripTossService.State(Bearer);
        if (!state.MoldChunkDrewThisCombat && !CombatManager.Instance.IsOverOrEnding)
        {
            state.MoldChunkDrewThisCombat = true;
            await Draw(context, 1);
        }
    }

    protected override void OnUpgrade() => Upgrade("Grow", 2);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyPickAndChoose() : GripTossCard(1, CardType.Skill, CardRarity.Common, TargetType.Self, "osty_pick_and_choose")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Draw", 2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Draw(context, Number("Draw"));
        await SelectAndGripAsync(context, 1);
    }

    protected override void OnUpgrade() => Upgrade("Draw", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstySlipHand() : GripTossCard(0, CardType.Skill, CardRarity.Common, TargetType.Self, "osty_slip_hand")
{
    public override TargetType TargetType => IsUpgraded ? TargetType.AnyEnemy : TargetType.Self;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];
    private protected override bool IsConditionalEffectActive =>
        CombatState is not null && !GripTossService.State(Bearer).SlipHandDrewThisTurn &&
        GripTossService.Hand(Owner).Any(card => card != this);

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        if (!IsUpgraded)
            global::Osty.Visuals.OstyCardMotion.Play(this);
        bool tossed;
        if (IsUpgraded)
            tossed = await SelectAndTossAsync(context, play.Target);
        else
        {
            var random = GripTossService.SampleCards(Owner, GripTossService.Hand(Owner).Where(card => card != this), 1);
            tossed = random.Length > 0 && await GripTossService.TossCardAsync(context, random[0]);
        }
        var state = GripTossService.State(Bearer);
        if (tossed && !state.SlipHandDrewThisTurn && Bearer.IsAlive && !CombatManager.Instance.IsOverOrEnding)
        {
            state.SlipHandDrewThisTurn = true;
            await Draw(context, 1);
        }
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyHeavyHeave() : GripTossCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, "osty_heavy_heave")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Strip", 3), new DynamicVar("Bonus", 6), new DynamicVar("Vulnerable", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("TOSS"), BoneTips.For("STRIP"), HoverTipFactory.FromPower<VulnerablePower>()];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        // The release follows the hand picker. The no-target path still gets a gesture.
        if (!GripTossService.CanToss(Bearer) || GripTossService.Hand(Owner).All(card => card == this))
        {
            global::Osty.Visuals.OstyCardMotion.Play(this);
            return;
        }
        bool stripped = await Strip(context, Number("Strip"));
        bool tossed = await SelectAndTossAsync(context, play.Target, stripped ? Number("Bonus") : 0);
        if (stripped && tossed && play.Target is { IsAlive: true })
            await PowerCmd.Apply<VulnerablePower>(context, play.Target, Number("Vulnerable"), Bearer, this);
    }

    protected override void OnUpgrade()
    {
        Upgrade("Bonus", 3);
        Upgrade("Vulnerable", 1);
    }
}
