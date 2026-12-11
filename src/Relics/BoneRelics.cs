using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using BaseLib.Utils;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Cards;
using Osty.Character;
using Osty.Mechanics;

namespace Osty.Relics;

internal interface IOstyTurnStatusRelic
{
    void OnPlayerTurnBegin();
}

public abstract class OstyRelic(string icon, bool separateLargeIcon = false, string? fallbackIcon = null) : CustomRelicModel
{
    public override string PackedIconPath => ResolveItemPath(icon, "", fallbackIcon);
    protected override string PackedIconOutlinePath => ResolveItemPath(icon, "_outline", fallbackIcon);
    protected override string BigIconPath => separateLargeIcon
        ? ResolveItemPath(icon, "_large", fallbackIcon, fallbackLarge: true)
        : PackedIconPath;

    private static string ResolveItemPath(string name, string suffix, string? fallback, bool fallbackLarge = true)
    {
        string primary = $"res://Osty/items/{name}{suffix}.res";
        if (string.IsNullOrEmpty(fallback) || Godot.ResourceLoader.Exists(primary))
            return primary;
        string fbSuffix = fallbackLarge ? suffix : "";
        string secondary = $"res://Osty/items/{fallback}{fbSuffix}.res";
        return Godot.ResourceLoader.Exists(secondary) ? secondary : $"res://Osty/items/{fallback}.res";
    }
}

[Pool(typeof(RibwrightRelicPool))]
public sealed class SpareKnuckle() : OstyRelic("spare_knuckle", separateLargeIcon: true)
{
    public override RelicRarity Rarity => RelicRarity.Common;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("COLLAPSE"), BoneTips.For("GROW")];

    public override Task BeforeCombatStart()
    {
        Status = RelicStatus.Active;
        return Task.CompletedTask;
    }

    internal void MarkUsed() => Status = RelicStatus.Disabled;

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}

[Pool(typeof(RibwrightRelicPool))]
public sealed class SharpenedPhalanx() : OstyRelic("sharpened_phalanx", separateLargeIcon: true)
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("STRIP")];
}

[Pool(typeof(RibwrightRelicPool))]
public sealed class FossilMarrow() : OstyRelic("fossil_marrow", separateLargeIcon: true)
{
    public override RelicRarity Rarity => RelicRarity.Rare;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW"), BoneTips.For("BONE_MASS_POWER")];

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != Owner.Creature.Side || !Owner.Creature.IsAlive)
            return;
        if (GripTossService.ExistingState(Owner.Creature) is { } gripState)
            await GripTossService.FinishTurnAsync(context, Owner, gripState);
        if (Owner.Creature.IsAlive && BoneMassService.Current(Owner.Creature) >= 15)
        {
            Flash();
            await CreatureCmd.GainBlock(Owner.Creature, 4, ValueProp.Unpowered, null);
        }
    }
}

[Pool(typeof(RibwrightRelicPool))]
public sealed class OverclockedBoneCore() : OstyRelic("overclocked_bone_core", separateLargeIcon: true), IOstyTurnStatusRelic
{
    public override RelicRarity Rarity => RelicRarity.Ancient;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW"), BoneTips.For("COLLAPSE")];

    public override async Task AfterObtained()
    {
        if (Owner.Relics.OfType<PhalanxCore>().FirstOrDefault() is { } core)
            await RelicCmd.Remove(core);
    }

    public override async Task BeforeCombatStart()
    {
        Status = RelicStatus.Active;
        Flash();
        await BoneMassService.GrowAsync(new ThrowingPlayerChoiceContext(), Owner.Creature, 6);
    }

    public void OnPlayerTurnBegin()
    {
        Status = RelicStatus.Active;
    }

    internal void MarkUsedThisRound() => Status = RelicStatus.Normal;
    internal void MarkPendingEnergy() => Status = RelicStatus.Active;

    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || !player.Creature.IsAlive)
            return;
        var state = BoneMassService.State(player.Creature);
        if (state.PendingOverclockedEnergy)
        {
            state.PendingOverclockedEnergy = false;
            Flash();
            await PlayerCmd.GainEnergy(1, player);
        }
        Status = RelicStatus.Active;
        Flash();
        await BoneMassService.GrowAsync(context, player.Creature, 2);
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}

[HarmonyPatch(typeof(Pael), "GenerateInitialOptions")]
internal static class PaelBoneCorePatch
{
    private static void Postfix(Pael __instance, ref IReadOnlyList<EventOption> __result)
    {
        var owner = __instance.Owner;
        if (owner is null || !owner.Relics.OfType<PhalanxCore>().Any() ||
            owner.Relics.OfType<OverclockedBoneCore>().Any())
            return;

        var relic = ModelDb.Relic<OverclockedBoneCore>().ToMutable();
        if (!relic.IsAllowed(owner.RunState))
            return;

        var option = Traverse.Create(__instance).Method("RelicOption", [typeof(RelicModel), typeof(string)], [relic, "INITIAL"])
            .GetValue<EventOption>();
        var options = __result.ToList();
        if (options.Count >= 3)
            options[0] = option;
        else
            options.Add(option);
        __result = options;
    }
}
