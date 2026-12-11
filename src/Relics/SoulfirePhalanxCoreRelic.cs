using System.Collections.Generic;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Rooms;
using Osty.Cards;
using Osty.Character;
using Osty.Mechanics;

namespace Osty.Relics;

[Pool(typeof(RibwrightRelicPool))]
public sealed class SoulfirePhalanxCore() : OstyRelic("soulfire_phalanx_core", separateLargeIcon: true, fallbackIcon: "phalanx_core")
{
    private bool _loanGrantedThisCombat;

    public override RelicRarity Rarity => RelicRarity.Starter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("GROW"), HoverTipFactory.FromCard<OstyBoneLoan>()];

    public override async Task BeforeCombatStart()
    {
        _loanGrantedThisCombat = false;
        Flash();
        await BoneMassService.GrowAsync(new ThrowingPlayerChoiceContext(), Owner.Creature, 6);
    }

    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || !player.Creature.IsAlive)
            return;

        Flash();
        await BoneMassService.GrowAsync(context, player.Creature, 2);
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || !player.Creature.IsAlive || _loanGrantedThisCombat ||
            player.Creature.CombatState?.RoundNumber != 1)
            return;

        _loanGrantedThisCombat = true;
        Flash();
        await OstyBoneLoan.CreateInHandAsync(Owner, 1);
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        _loanGrantedThisCombat = false;
        return Task.CompletedTask;
    }
}
