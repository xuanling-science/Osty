using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using Osty.Cards;
using Osty.Character;
using Osty.Mechanics;

namespace Osty.Relics;

[Pool(typeof(RibwrightRelicPool))]
public sealed class StrongBoneGlue() : OstyRelic("strong_bone_glue", separateLargeIcon: true)
{
    public override RelicRarity Rarity => RelicRarity.Common;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP")];

    public override Task BeforeCombatStart()
    {
        GripTossService.State(Owner.Creature);
        Status = RelicStatus.Active;
        return Task.CompletedTask;
    }

    public override async Task BeforeSideTurnEndEarly(PlayerChoiceContext context, CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != Owner.Creature.Side || !Owner.Creature.IsAlive ||
            Owner.Creature.CombatState?.RoundNumber != 1)
            return;
        var state = GripTossService.State(Owner.Creature);
        if (state.BoneGlueUsed)
            return;
        state.BoneGlueUsed = true;
        Status = RelicStatus.Disabled;
        if (state.FreeSlots <= 0)
            return;

        bool Eligible(CardModel card) => !GripTossService.IsGripped(card);
        if (!GripTossService.Hand(Owner).Any(Eligible))
            return;

        var prefs = new CardSelectorPrefs(new LocString("gameplay_ui", "OSTY-SELECT_GRIP"), 0, 1);
        var chosen = (await CardSelectCmd.FromHand(context, Owner, prefs, Eligible, this)).FirstOrDefault();
        if (chosen is not null && !CombatManager.Instance.IsOverOrEnding)
        {
            Flash();
            await GripTossService.GripAsync(context, chosen);
        }
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}

[Pool(typeof(RibwrightRelicPool))]
public sealed class ReturningKnuckle() : OstyRelic("returning_knuckle", separateLargeIcon: true), IOstyTurnStatusRelic
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GRIP"), BoneTips.For("TOSS")];

    public void OnPlayerTurnBegin() => Status = RelicStatus.Active;

    internal Task RecoverEnergyAsync()
    {
        if (!Owner.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return Task.CompletedTask;
        Status = RelicStatus.Normal;
        Flash();
        if (Owner.Creature.CombatState?.CurrentSide == Owner.Creature.Side)
            return PlayerCmd.GainEnergy(1, Owner);
        BoneMassService.State(Owner.Creature).PendingNextTurnEnergy++;
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}
