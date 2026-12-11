using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using Osty.Cards;
using Osty.Character;
using Osty.Mechanics;

namespace Osty.Potions;

[Pool(typeof(RibwrightPotionPool))]
public sealed class BagOfBoneShards() : OstealPotion("bag_of_bone_shards")
{
    public override PotionRarity Rarity => PotionRarity.Common;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new CardsVar(3)];
    public override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneChunk>(), BoneTips.For("GRIP")];

    protected override async Task OnUse(PlayerChoiceContext context, Creature? target)
    {
        int space = Math.Max(0, 10 - GripTossService.Hand(Owner).Count);
        int createCount = Math.Min(DynamicVars.Cards.IntValue, space);
        if (createCount <= 0 || CombatManager.Instance.IsOverOrEnding)
            return;

        var chunks = await OstyBoneChunk.CreateInHandAsync(Owner, createCount, upgraded: true);
        foreach (var chunk in chunks)
        {
            if (CombatManager.Instance.IsOverOrEnding || !Bearer.IsAlive ||
                GripTossService.State(Bearer).FreeSlots <= 0)
                break;
            if (chunk.Pile?.Type == PileType.Hand && !GripTossService.IsGripped(chunk))
                await GripTossService.GripAsync(context, chunk);
        }
    }
}
