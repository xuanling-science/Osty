using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Osty.Character;

namespace Osty.Visuals;

[HarmonyPatch(typeof(NEnergyCounter), nameof(NEnergyCounter.Create))]
internal static class OstyEnergyCounterControl
{
    private static WeakReference<OstyGripHandControl>? _activeHand;

    internal static OstyGripHandControl? ActiveHand =>
        _activeHand?.TryGetTarget(out var hand) == true && hand.IsActive ? hand : null;

    private static void Postfix(Player player, NEnergyCounter? __result)
    {
        if (__result is null || player.Character is not Ribwright || !LocalContext.IsMe(player))
            return;
        __result.GetNode<Control>("Layers/RotationLayers").Modulate = new Color("D7BDFF");
        _activeHand = new(new OstyGripHandControl(__result, player));
    }
}

[HarmonyPatch(typeof(NEnergyCounter), "RefreshLabel")]
internal static class OstyEnergyLabelPatch
{
    private static void Postfix(NEnergyCounter __instance)
    {
        if (__instance.Name != "OstyEnergyCounter")
            return;
        var label = __instance.GetNode<Label>("Label");
        if (label.Text.StartsWith("0/"))
            return;
        label.AddThemeColorOverride("font_color", new Color("F4F2EA"));
    }
}
