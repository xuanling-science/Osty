using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using Osty.Mechanics;

namespace Osty.Powers;

public sealed class DeferPaymentPower() : BoneDebtPower("defer_payment")
{
    public override PowerStackType StackType => PowerStackType.Single;

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != Owner.Side)
            return;

        ShowTrigger();
        await PowerCmd.Remove(this);
        BoneDebtService.UnchainAllAtTurnStart(Owner);
    }
}
