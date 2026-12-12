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
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using Osty.Character;
using Osty.Mechanics;
using Osty.Visuals;

namespace Osty.Cards;

[Pool(typeof(TokenCardPool))]
public sealed class OstyBoneLoan() : OstyCard(0, CardType.Skill, CardRarity.Token, TargetType.Self,
    "osty_bone_loan", showInCardLibrary: false, fallbackPortrait: "osty_bone_chunk")
{
    internal Player? Lender { get; set; }

    public override CardPoolModel Pool => ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<ColorlessCardPool>();
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.ForEnergy(this), HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("GROW")];
    protected override bool IsPlayable => Lender is null || Lender.Creature.IsAlive;

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        OstyDebtSfx.PlayLoan();
        await Energy(1);
        await Draw(context, 1);
        var lender = Lender ?? Owner;
        if (IsUpgraded && lender.Creature.IsAlive)
            await BoneMassService.GrowAsync(context, lender.Creature, Number("Grow"), source: this);
        await BoneDebtService.GrantDebtToLenderAsync(context, lender);
    }

    internal static async Task<CardModel> ShuffleIntoDrawAsync(Player borrower, Player lender)
    {
        var combat = borrower.Creature.CombatState!;
        var loan = (OstyBoneLoan)combat.CreateCard<OstyBoneLoan>(borrower);
        loan.Lender = lender;
        await CardPileCmd.AddGeneratedCardToCombat(loan, PileType.Draw, borrower, CardPilePosition.Random);
        OstyGripTossSfx.Chunk();
        return loan;
    }

    internal static async Task<CardModel[]> CreateInHandAsync(Player player, int count, bool upgraded = false)
    {
        if (count <= 0 || player.Creature.CombatState is not { } combat || !CombatManager.Instance.IsInProgress)
            return [];

        var cards = Enumerable.Range(0, count).Select(_ => (CardModel)combat.CreateCard<OstyBoneLoan>(player)).ToArray();
        if (upgraded)
            CardCmd.Upgrade(cards, CardPreviewStyle.None);
        await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Hand, player);
        OstyGripTossSfx.Chunk();
        return cards;
    }
}
