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
using Osty.Visuals;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCatchThis() : GripTossCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, "osty_catch_this")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Toss", 2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        var selected = await SelectHandAsync(context, "SELECT_TOSS", Number("Toss"), optional: true);
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await GripTossService.TossSequenceAsync(context, selected, play.Target);
    }

    protected override void OnUpgrade() => Upgrade("Toss", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyWarmPalmBone() : GripTossCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, "osty_warm_palm_bone")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Cap", 1), new DynamicVar("Block", 3)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP"), BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await PowerCmd.Apply<WarmPalmBonePower>(context, Bearer, Number("Block"), Bearer, this);
        if (Bearer.CombatState is not null)
            GripTossService.Expand(Bearer, Number("Cap"));
    }

    protected override void OnUpgrade() => Upgrade("Block", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyReleaseVolley() : GripTossCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self, "osty_release_volley")
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Draw", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("COLLAPSE"), BoneTips.For("GRIP"), BoneTips.For("TOSS")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<ReleaseVolleyPower>(context, Bearer, Number("Draw"), Bearer, this);
    }

    protected override void OnUpgrade() => Upgrade("Draw", 1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyFistCrush() : GripTossCard(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "osty_fist_crush")
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Grow", 5), new BlockVar(4, ValueProp.Unpowered)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP"), BoneTips.For("GROW")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var cards = GripTossService.State(Bearer).GrippedCards();
        if (cards.Length == 0)
            return;

        OstyGripTossSfx.Crush();
        int discarded = 0;
        foreach (var card in cards)
        {
            if (card.Pile?.Type != PileType.Hand || CombatManager.Instance.IsOverOrEnding)
                continue;
            await CardCmd.Discard(context, card);
            discarded++;
        }
        if (discarded > 0 && Bearer.IsAlive && !CombatManager.Instance.IsOverOrEnding)
        {
            await Grow(context, discarded * Number("Grow"));
            if (Bearer.IsAlive && !CombatManager.Instance.IsOverOrEnding)
                await CreatureCmd.GainBlock(Bearer, discarded * Number("Block"), ValueProp.Unpowered, null);
        }
    }

    protected override void OnUpgrade()
    {
        Upgrade("Grow", 2);
        DynamicVars.Block.UpgradeValueBy(2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyGhostflameCoat() : GripTossCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self, "osty_ghostflame_coat")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var discardPile = PileType.Discard.GetPile(Owner);
        if (discardPile.Cards.Count == 0 || GripTossService.Hand(Owner).Count >= 10)
            return;

        var prefs = new CardSelectorPrefs(new LocString("gameplay_ui", "OSTY-SELECT_DISCARD_COAT"), 1);
        var chosen = (await CardSelectCmd.FromCombatPile(context, discardPile, Owner, prefs, null)).FirstOrDefault();
        if (chosen is not null && !CombatManager.Instance.IsOverOrEnding)
        {
            await CardPileCmd.Add(chosen, PileType.Hand);
            if (!CombatManager.Instance.IsOverOrEnding && chosen.Pile?.Type == PileType.Hand &&
                !GripTossService.IsGripped(chosen))
                await GripTossService.GripAsync(context, chosen);
        }
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBoneBoomerang() : GripTossCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, "osty_bone_boomerang"),
    ITossBehaviorCard
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(6, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS"), BoneTips.For("GRIP")];

    int ITossBehaviorCard.ExtraTossDamage => IsUpgraded ? 3 : 0;
    async Task ITossBehaviorCard.OnAfterTossedAsync(TossResolutionContext context)
    {
        if (context.IsReTossEcho || context.KeptInHand || Pile?.Type != PileType.Discard ||
            GripTossService.Hand(Owner).Count >= 10 || !context.State.BoomerangReturnedThisTurn.Add(this))
            return;
        await CardPileCmd.Add(this, PileType.Hand);
        OstyGripTossSfx.Boomerang();
        if (context.WasGripped && !CombatManager.Instance.IsOverOrEnding && Pile?.Type == PileType.Hand &&
            context.State.FreeSlots > 0)
            await GripTossService.GripAsync(context.Choice, this);
    }

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return Hit(context, play);
    }
    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3);
}
