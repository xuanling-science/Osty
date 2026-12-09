using System.Collections.Generic;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Cards;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;

namespace Osty.Potions;

public abstract class OstealPotion(string icon) : CustomPotionModel
{
    public override PotionUsage Usage => PotionUsage.CombatOnly;
    public override TargetType TargetType => TargetType.Self;
    public override string CustomPackedImagePath => $"res://Osty/items/{icon}.res";
    public override string CustomPackedOutlinePath => $"res://Osty/items/{icon}_outline.res";
    public override string CustomLargeImagePath => CustomPackedImagePath;
    protected Creature Bearer => Owner.Creature;
}

[Pool(typeof(RibwrightPotionPool))]
public sealed class BoneDustPotion() : OstealPotion("bone_dust_potion")
{
    public override PotionRarity Rarity => PotionRarity.Common;
    public override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];
    protected override Task OnUse(PlayerChoiceContext context, Creature? target) => BoneMassService.GrowAsync(context, Bearer, 9);
}

[Pool(typeof(RibwrightPotionPool))]
public sealed class ShatterElixir() : OstealPotion("shatter_elixir")
{
    public override PotionRarity Rarity => PotionRarity.Uncommon;
    public override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW"), BoneTips.For("BONE_MASS_POWER")];
    protected override async Task OnUse(PlayerChoiceContext context, Creature? target)
    {
        await BoneMassService.GrowAsync(context, Bearer, 5);
        int spent = await BoneMassService.SpendAsync(context, Bearer, isStrip: false, limit: 10);
        if (spent > 0 && Bearer.CombatState is { } combat)
            await CreatureCmd.Damage(context, combat.HittableEnemies, 3 * spent, ValueProp.Unpowered, Bearer);
    }
}

[Pool(typeof(RibwrightPotionPool))]
public sealed class LiquidCalcium() : OstealPotion("liquid_calcium")
{
    public override PotionRarity Rarity => PotionRarity.Rare;
    public override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("CALCIFY_POWER")];
    protected override Task OnUse(PlayerChoiceContext context, Creature? target) =>
        PowerCmd.Apply<CalcifyPower>(context, Bearer, 2, Bearer, null);
}
