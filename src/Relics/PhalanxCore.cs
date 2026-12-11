using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using Osty.Character;
using Osty.Mechanics;

namespace Osty.Relics;

[Pool(typeof(RibwrightRelicPool))]
public sealed class PhalanxCore() : OstyRelic("phalanx_core", separateLargeIcon: true)
{
    public override RelicRarity Rarity => RelicRarity.Starter;
    public override RelicModel? GetUpgradeReplacement() => ModelDb.Relic<SoulfirePhalanxCore>();

    public override async Task BeforeCombatStart()
    {
        Flash();
        await BoneMassService.GrowAsync(new ThrowingPlayerChoiceContext(), Owner.Creature, 4);
    }

    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || !player.Creature.IsAlive)
            return;

        Flash();
        await BoneMassService.GrowAsync(context, player.Creature, 1);
    }
}
