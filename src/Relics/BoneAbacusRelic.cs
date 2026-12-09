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
    public override RelicRarity Rarity => RelicRarity.Common;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<OstyBoneLoan>()];

    public override Task BeforeCombatStart()
    {
        Status = RelicStatus.Active;
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.Creature.CombatState?.RoundNumber != 1)
            return;

        Status = RelicStatus.Disabled;
        Flash();
        await OstyBoneLoan.CreateInHandAsync(Owner, 1);
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}
