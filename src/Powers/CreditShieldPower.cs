using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Cards;

namespace Osty.Powers;

public sealed class CreditShieldPower() : BoneDebtPower("credit_shield")
{
    public override async Task AfterCardPlayed(PlayerChoiceContext context, CardPlay cardPlay)
    {
        if (cardPlay.Card is not OstyBoneLoan || cardPlay.Card.Owner.Creature != Owner || !Owner.IsAlive)
            return;

        ShowTrigger();
        await CreatureCmd.GainBlock(Owner, Amount, ValueProp.Unpowered, null);
    }
}
