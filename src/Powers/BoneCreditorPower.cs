using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using Osty.Cards;

namespace Osty.Powers;

public sealed class BoneCreditorPower() : BoneDebtPower("bone_creditor")
{
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player.Creature != Owner || !Owner.IsAlive)
            return;

        ShowTrigger();
        await OstyBoneLoan.CreateInHandAsync(player, Amount);
    }
}
