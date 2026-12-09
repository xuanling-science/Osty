using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Rooms;
using Osty.Cards;
using Osty.Character;
using Osty.Mechanics;

namespace Osty.Relics;

[Pool(typeof(RibwrightRelicPool))]
public sealed class PawnReceiptRelic() : OstyRelic("pawn_receipt", separateLargeIcon: true, fallbackIcon: "bone_abacus"), IOstyTurnStatusRelic
{
    public override RelicRarity Rarity => RelicRarity.Shop;
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneDebt>(), HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("GRIP")];

    public override Task BeforeCombatStart()
    {
        Status = RelicStatus.Active;
        return Task.CompletedTask;
    }

    public void OnPlayerTurnBegin() => Status = RelicStatus.Active;

    internal async Task OnActiveDebtRepaidAsync(PlayerChoiceContext context)
    {
        Status = RelicStatus.Normal;
        Flash();
        if (CombatManager.Instance.IsOverOrEnding || !Owner.Creature.IsAlive ||
            GripTossService.Hand(Owner).Count >= 10)
            return;

        var created = await OstyBoneChunk.CreateInHandAsync(Owner, 1, upgraded: false);
        if (created.FirstOrDefault() is { } chunk && !CombatManager.Instance.IsOverOrEnding &&
            GripTossService.State(Owner.Creature).FreeSlots > 0)
        {
            await GripTossService.GripAsync(context, chunk);
        }
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}
