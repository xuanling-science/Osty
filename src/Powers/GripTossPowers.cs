using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Mechanics;

namespace Osty.Powers;

public abstract class GripTossPower(string icon) : OstyBuff
{
    public override string CustomPackedIconPath => $"res://Osty/items/{icon}.res";
}

public sealed class WarmPalmBonePower() : GripTossPower("warm_palm_bone")
{
    internal async Task BlockAtTurnEndAsync(int grippedCount)
    {
        ShowTrigger();
        await CreatureCmd.GainBlock(Owner, Amount * grippedCount, ValueProp.Unpowered, null);
    }
}

public sealed class ReleaseVolleyPower() : GripTossPower("release_volley")
{
    internal async Task OnCollapseAsync(PlayerChoiceContext context)
    {
        if (Owner.Player is not { } player || !GripTossService.CanToss(Owner))
            return;
        ShowTrigger();
        var gripped = GripTossService.State(Owner).GrippedCards();
        await GripTossService.TossSequenceAsync(context, gripped, interval: 0.12f);
        if (Owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await CardPileCmd.Draw(context, Amount, player);
    }
}

public sealed class ThousandHandsFakePower() : GripTossPower("thousand_hands_fake")
{
    public override PowerStackType StackType => PowerStackType.Single;
}

public sealed class IronGripTurnPower() : GripTossPower("iron_grip")
{
    public override Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants) =>
        side == Owner.Side && participants.Contains(Owner) ? PowerCmd.Remove(this) : Task.CompletedTask;
}
