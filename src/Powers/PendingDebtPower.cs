using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Entities.Powers;

namespace Osty.Powers;

// A model for the native status widget only. It is never applied to a creature's powers.
public sealed class PendingDebtPower : CustomPowerModel
{
    private int _pendingDebt;

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override string CustomPackedIconPath => "res://Osty/items/pending_debt.res";
    public override string CustomBigIconPath => CustomPackedIconPath;
    public override int DisplayAmount => _pendingDebt;

    internal void SetPendingDebt(int amount)
    {
        if (amount == _pendingDebt)
            return;

        _pendingDebt = amount;
        InvokeDisplayAmountChanged();
    }
}
