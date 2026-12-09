using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using Osty.Character;

namespace Osty;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public static void Initialize()
    {
        new Harmony("Osty").PatchAll(typeof(ModEntry).Assembly);
        OstyPortraitRendering.Queue();
        Log.Info("[Osty] Character, Bone Mass, Grip and Toss loaded.");
    }
}
