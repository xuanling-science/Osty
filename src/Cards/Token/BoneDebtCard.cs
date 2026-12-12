using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using Osty.Mechanics;
using Osty.Relics;
using Osty.Visuals;

namespace Osty.Cards;

[Pool(typeof(TokenCardPool))]
public sealed class OstyBoneDebt() : OstyCard(1, CardType.Status, CardRarity.Token, TargetType.Self,
    "osty_bone_debt", showInCardLibrary: false, fallbackPortrait: "osty_bone_chunk"), ITossBehaviorCard
{
    public override CardPoolModel Pool => ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<StatusCardPool>();
    public override int MaxUpgradeLevel => 0;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("DEFAULT"), BoneTips.For("BONE_MASS_POWER"), BoneTips.For("TOSS")];

    CardType ITossBehaviorCard.EffectiveTossType => CardType.Status;
    bool ITossBehaviorCard.ExhaustOnToss => true;

    async Task ITossBehaviorCard.OnAfterTossedAsync(TossResolutionContext context)
    {
        if (context.WaiveDebtTossPenalty)
            return;

        int penalty = BoneDebtService.TossPenalty(Owner.Creature);
        OstyDebtSfx.DebtCollect(0);
        int totalPenaltyLost = await BoneDebtService.ApplyDebtPenaltyAsync(context.Choice, Owner.Creature, penalty);
        await BoneDebtService.RecordAndDispatchAfterTossPenaltyAsync(context.Choice, Owner.Creature,
            context.WasExhausted, totalPenaltyLost);
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        OstyDebtSfx.PlayRepay();
        if (CombatManager.Instance.IsOverOrEnding || Bearer.CombatState is null)
            return;
        var state = BoneDebtService.State(Bearer);
        if (!state.PawnReceiptUsedThisTurn &&
            Owner.Relics.OfType<PawnReceiptRelic>().FirstOrDefault() is { } receipt)
        {
            state.PawnReceiptUsedThisTurn = true;
            await receipt.OnActiveDebtRepaidAsync(context);
        }
    }

    internal static async Task<CardModel[]> CreateInHandAsync(Player player, int count)
    {
        if (count <= 0 || player.Creature.CombatState is not { } combat || !CombatManager.Instance.IsInProgress)
            return [];

        var cards = Enumerable.Range(0, count).Select(_ => (CardModel)combat.CreateCard<OstyBoneDebt>(player)).ToArray();
        await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Hand, player);
        foreach (var card in cards)
            BoneDebtService.OnDebtEnteredHand(card);
        return cards;
    }
}
