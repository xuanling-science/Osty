using System;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;

namespace Osty.Mechanics;

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.GetDamageResultsPreview))]
internal static class DamagePreviewPatch
{
    [ThreadStatic]
    private static bool _active;

    public static bool IsActive => _active;

    private static void Prefix(out bool __state)
    {
        __state = _active;
        _active = true;
    }

    private static void Finalizer(bool __state) => _active = __state;
}
