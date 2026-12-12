using System.Collections.Generic;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using Osty.Mechanics;

namespace Osty.Cards;

[Pool(typeof(TokenCardPool))]
public sealed class OstyBoneCocoon() : OstyCard(1, CardType.Skill, CardRarity.Token, TargetType.Self,
    "osty_bone_cocoon", showInCardLibrary: false, fallbackPortrait: "osty_bone_chunk"), ITossBehaviorCard
{
    internal CardModel? SealedCard { get; private set; }
    internal Player? SealedOwner { get; private set; }
    internal int IncubationStepBonus { get; private set; } = 2;
    internal bool IsHatched { get; set; }
    internal Task? HatchTask { get; set; }

    public override CardPoolModel Pool => ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<ColorlessCardPool>();
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override int MaxUpgradeLevel => 0;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new StringVar("Summary", "")];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("INCUBATE"), BoneTips.For("GRIP")];
    bool ITossBehaviorCard.ExhaustOnToss => true;

    internal void BindSealed(CardModel sealedCard, Player sealedOwner, int stepBonus)
    {
        SealedCard = sealedCard;
        SealedOwner = sealedOwner;
        IncubationStepBonus = stepBonus;
        IsHatched = false;
        HatchTask = null;
        RefreshSummary();
    }

    internal void ClearSealed()
    {
        SealedCard = null;
        SealedOwner = null;
        RefreshSummary();
    }

    internal void RefreshSummary()
    {
        if (DynamicVars["Summary"] is not StringVar summaryVar)
            return;

        if (SealedCard is null || SealedOwner is null)
        {
            summaryVar.StringValue = "";
            return;
        }

        string ownerName = SealedOwner.Character.Title.GetFormattedText();
        string cardName = SealedCard.Title;
        var rec = BoneCocoonService.GetRecord(Owner.Creature.CombatState, SealedCard);
        int steps = rec?.TotalIncubations ?? 0;
        string bonusText = BoneCocoonService.FormatBonus(rec);
        var loc = new LocString("gameplay_ui", "OSTY-COCOON_SUMMARY");
        loc.Add("Owner", ownerName);
        loc.Add("Card", cardName);
        loc.Add("Steps", steps);
        loc.Add("MaxSteps", BoneCocoonService.MaxIncubationsPerCard);
        loc.Add("Bonus", bonusText);
        summaryVar.StringValue = "\n" + loc.GetFormattedText();
    }

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        // Cocoon cannot duplicate its sealed card; clones are inert empty shells.
        SealedCard = null;
        SealedOwner = null;
        IsHatched = true;
        HatchTask = null;
        RefreshSummary();
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await BoneCocoonService.HatchAsync(context, this);
    }

    async Task ITossBehaviorCard.OnAfterTossedAsync(TossResolutionContext context)
    {
        if (!context.KeptInHand)
            await BoneCocoonService.HatchAsync(context.Choice, this);
    }
}
