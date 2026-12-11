using System;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Mechanics;

namespace Osty.Powers;

public sealed class BoneMassPower : CustomPowerModel
{
    private int _pendingAbsorption;
    private bool _pendingFromEnemyAttack;
    internal int PendingAbsorption => _pendingAbsorption;

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override string CustomPackedIconPath => "res://Osty/icons/bone_mass.res";
    public override string CustomBigIconPath => CustomPackedIconPath;

    public override decimal ModifyHpLostBeforeOsty(Creature target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, DamagePreviewTiming timing)
    {
        if (target != Owner || amount <= 0 || !BoneMassService.CanAbsorbDamage(target, props, dealer, cardSource))
        {
            return amount;
        }

        // Damage results store whole HP points. A fractional remainder must not consume a whole bone.
        int absorbed = (int)Math.Min(Amount, decimal.Floor(amount));
        if (timing == DamagePreviewTiming.None && !DamagePreviewPatch.IsActive)
        {
            _pendingAbsorption = absorbed;
            _pendingFromEnemyAttack = BoneMassService.IsEnemyAttack(target, props, dealer);
        }

        return amount - absorbed;
    }

    public override Task AfterModifyingHpLostBeforeOsty()
    {
        int absorbed = _pendingAbsorption;
        bool fromEnemyAttack = _pendingFromEnemyAttack;
        _pendingAbsorption = 0;
        _pendingFromEnemyAttack = false;
        return absorbed == 0 ? Task.CompletedTask : ResolveAbsorptionAsync(absorbed, fromEnemyAttack);
    }

    private async Task ResolveAbsorptionAsync(int absorbed, bool fromEnemyAttack)
    {
        await BoneMassService.LoseToAttackAsync(this, absorbed);
        if (fromEnemyAttack && Owner.IsAlive && !CombatManager.Instance.IsOverOrEnding &&
            Owner.GetPower<AbsoluteBoneGuardPower>() is { } guard)
        {
            await guard.RecordAttackBoneAbsorbedAsync(absorbed);
        }
    }
}
