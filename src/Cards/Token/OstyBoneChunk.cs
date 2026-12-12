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
using Osty.Mechanics;
using Osty.Visuals;

namespace Osty.Cards;

[Pool(typeof(TokenCardPool))]
public sealed class OstyBoneChunk() : OstyCard(0, CardType.Skill, CardRarity.Token, TargetType.Self,
    "osty_bone_chunk", showInCardLibrary: false), ITossBehaviorCard
{
    public override CardPoolModel Pool => ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<ColorlessCardPool>();
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(2), new DynamicVar("TossBonus", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW"), BoneTips.For("TOSS")];

    CardType ITossBehaviorCard.EffectiveTossType => CardType.Attack;
    int ITossBehaviorCard.ExtraTossDamage => Number("TossBonus");
    bool ITossBehaviorCard.ExhaustOnToss => true;

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        OstyGripTossSfx.Grow();
        await Grow(context, Number("Grow"));
    }

    protected override void OnUpgrade()
    {
        Upgrade("Grow", 1);
        Upgrade("TossBonus", 2);
    }

    internal static async Task<CardModel[]> CreateInHandAsync(Player player, int count, bool upgraded = false)
    {
        if (count <= 0 || player.Creature.CombatState is not { } combat || !CombatManager.Instance.IsInProgress)
            return [];

        var cards = Enumerable.Range(0, count).Select(_ => (CardModel)combat.CreateCard<OstyBoneChunk>(player)).ToArray();
        if (upgraded)
            CardCmd.Upgrade(cards, CardPreviewStyle.None);
        await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Hand, player);
        OstyGripTossSfx.Chunk();
        return cards;
    }
}
