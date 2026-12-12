using HarmonyLib;
using MegaCrit.Sts2.Core.Animation;
using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace Osty.Character;

[HarmonyPatch(typeof(NCreature), nameof(NCreature.SetAnimationTrigger))]
internal static class OstyCastAnimationPatch
{
    private static bool Prefix(NCreature __instance, ref string trigger)
    {
        if (__instance.Entity.Player?.Character is Ribwright &&
            (trigger == CreatureAnimator.castTrigger || trigger == CreatureAnimator.attackTrigger ||
             trigger == CreatureAnimator.powerUpTrigger || trigger == VanillaOsty.pokeAnim) &&
            Osty.Visuals.OstyCardMotion.Controller(__instance) is { } motion &&
            motion.HasMethod("is_acting") && motion.Call("is_acting").AsBool())
            return false;

        // The native animator accepts Cast, but the v0.114.0 Osty skeleton has no cast clip.
        if (trigger == CreatureAnimator.castTrigger && __instance.Entity.Player?.Character is Ribwright &&
            __instance.Visuals.SpineBody?.HasAnimation(AnimState.castAnim) == false)
        {
            trigger = VanillaOsty.pokeAnim;
        }
        return true;
    }
}
