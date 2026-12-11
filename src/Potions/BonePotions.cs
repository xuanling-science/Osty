using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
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
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Grow", 9)];
    public override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];
    protected override Task OnUse(PlayerChoiceContext context, Creature? target) =>
        BoneMassService.GrowAsync(context, Bearer, DynamicVars["Grow"].IntValue);
}

[Pool(typeof(RibwrightPotionPool))]
public sealed class ShatterElixir() : OstealPotion("shatter_elixir")
{
    public override PotionRarity Rarity => PotionRarity.Uncommon;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Triggers", 1), new DamageVar(10, ValueProp.Unpowered)];
    public override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("COLLAPSE")];
    protected override async Task OnUse(PlayerChoiceContext context, Creature? target)
    {
        int triggers = DynamicVars["Triggers"].IntValue;
        for (int i = 0; i < triggers; i++)
        {
            if (!Bearer.IsAlive || CombatManager.Instance.IsOverOrEnding)
                return;
            await BoneMassService.TriggerSimulatedCollapseAsync(context, Bearer);
        }
        if (Bearer.IsAlive && !CombatManager.Instance.IsOverOrEnding &&
            Bearer.CombatState is { HittableEnemies.Count: > 0 } combat)
        {
            await CreatureCmd.Damage(context, combat.HittableEnemies.ToArray(),
                DynamicVars.Damage.BaseValue, ValueProp.Unpowered, Bearer);
        }
    }
}

[Pool(typeof(RibwrightPotionPool))]
public sealed class LiquidCalcium() : OstealPotion("liquid_calcium")
{
    public override PotionRarity Rarity => PotionRarity.Rare;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<CalcifyPower>(2)];
    public override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("CALCIFY_POWER")];
    protected override Task OnUse(PlayerChoiceContext context, Creature? target) =>
        PowerCmd.Apply<CalcifyPower>(context, Bearer, DynamicVars["CalcifyPower"].IntValue, Bearer, null);
}
