using HarmonyLib;
using MegaCrit.Sts2.Core.Animation;
using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace Osty.Character;

[HarmonyPatch(typeof(NCreature), nameof(NCreature.SetAnimationTrigger))]
internal static class OstyCastAnimationPatch
{
    private static void Prefix(NCreature __instance, ref string trigger)
    {
        // The native animator accepts Cast, but the v0.114.0 Osty skeleton has no cast clip.
        if (trigger == CreatureAnimator.castTrigger && __instance.Entity.Player?.Character is Ribwright &&
            __instance.Visuals.SpineBody?.HasAnimation(AnimState.castAnim) == false)
        {
            trigger = VanillaOsty.pokeAnim;
        }
    }
}
