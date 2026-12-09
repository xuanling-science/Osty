using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Osty.Character;

namespace Osty.Visuals;

[HarmonyPatch(typeof(NCreature))]
internal static class OstyBattlePresentationPatch
{
    private const int StartingMaxHp = 75;
    private static readonly Action<NCreature, Node> UpdateBounds =
        AccessTools.MethodDelegate<Action<NCreature, Node>>(
            AccessTools.DeclaredMethod(typeof(NCreature), "UpdateBounds", [typeof(Node)]));

    [HarmonyPostfix]
    [HarmonyPatch(nameof(NCreature._Ready))]
    private static void OnReady(NCreature __instance)
    {
        var creature = __instance.Entity;
        if (creature.Player is not { Character: Ribwright } player)
            return;

        float initialScale = __instance.Visuals.DefaultScale;
        void Resize(int maxHp, float duration)
        {
            float scale = initialScale * MathF.Sqrt(Math.Max(maxHp, StartingMaxHp) / (float)StartingMaxHp);
            if (!Mathf.IsEqualApprox(scale, __instance.Visuals.DefaultScale))
                __instance.SetDefaultScaleTo(scale, duration);
        }

        void OnMaxHpChanged(int _, int maxHp) => Resize(maxHp, 0.24f);
        creature.MaxHpChanged += OnMaxHpChanged;
        __instance.TreeExiting += () => creature.MaxHpChanged -= OnMaxHpChanged;
        Resize(creature.MaxHp, 0f);
        OstyPendingDebtDisplay.Attach(__instance, player);
    }

    [HarmonyPostfix]
    [HarmonyPatch("DoScaleTween")]
    private static void FollowVisualScale(NCreature __instance)
    {
        if (__instance.Entity.Player?.Character is Ribwright)
            UpdateBounds(__instance, __instance.Visuals);
    }
}
