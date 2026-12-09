using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using Osty.Cards;
using Osty.Character;
using Osty.Mechanics;

namespace Osty.Relics;

[Pool(typeof(RibwrightRelicPool))]
public sealed class BoneRubbingRelic() : OstyRelic("bone_rubbing", separateLargeIcon: true, fallbackIcon: "fossil_marrow"), IOstyTurnStatusRelic
{
    public override RelicRarity Rarity => RelicRarity.Rare;
    public override bool ShowCounter => CombatManager.Instance.IsInProgress && Owner?.Creature?.CombatState is not null;
    public override int DisplayAmount => ShowCounter ? BoneMassService.MaxThisCombat(Owner.Creature) : 0;

    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyUnleash>(), HoverTipFactory.FromCard<OstyBoneRampage>(), BoneTips.For("BONE_MASS_POWER")];

    public override Task BeforeCombatStart()
    {
        Status = RelicStatus.Active;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public void OnPlayerTurnBegin()
    {
        Status = RelicStatus.Active;
        InvokeDisplayAmountChanged();
    }

    internal void RefreshCounter() => InvokeDisplayAmountChanged();
    internal void MarkUsedThisTurn() => Status = RelicStatus.Normal;

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    internal static int EffectiveUnleashBone(CardModel card)
    {
        var owner = card.Owner.Creature;
        int current = BoneMassService.Current(owner);
        if (owner.CombatState is null || !CombatManager.Instance.IsInProgress)
            return current;
        var state = BoneMassService.ActiveState(owner);
        if (state is not null && !state.BoneRubbingUsedThisTurn &&
            card.Owner.Relics.OfType<BoneRubbingRelic>().Any())
        {
            return Math.Max(current, state.MaxBoneMassThisCombat);
        }
        return current;
    }
}
