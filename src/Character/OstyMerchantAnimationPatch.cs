using HarmonyLib;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;

namespace Osty.Character;

[HarmonyPatch(typeof(NMerchantCharacter), nameof(NMerchantCharacter.PlayAnimation))]
internal static class OstyMerchantAnimationPatch
{
    private static void Prefix(NMerchantCharacter __instance, ref string anim)
    {
        if (anim != "relaxed_loop" || !__instance.HasMeta("osty_merchant"))
            return;

        // Osty's original idle poses the fingertips one after another. Slow it to a thinking tap.
        anim = "idle_loop";
        new MegaSprite(__instance.GetChild(0)).GetAnimationState().SetTimeScale(0.55f);
    }
}
