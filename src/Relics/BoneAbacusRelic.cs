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

namespace Osty.Relics;

[Pool(typeof(RibwrightRelicPool))]
public sealed class BoneAbacus() : OstyRelic("bone_abacus", separateLargeIcon: true, fallbackIcon: "spare_knuckle")
{
    private bool _triggeredThisCombat;

    public override RelicRarity Rarity => RelicRarity.Common;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<OstyBoneLoan>()];

    public override Task BeforeCombatStart()
    {
        _triggeredThisCombat = false;
        Status = RelicStatus.Active;
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || !player.Creature.IsAlive || _triggeredThisCombat ||
            player.Creature.CombatState?.RoundNumber != 1)
            return;

        _triggeredThisCombat = true;
        Status = RelicStatus.Disabled;
        Flash();
        await OstyBoneLoan.CreateInHandAsync(Owner, 1);
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        _triggeredThisCombat = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}
