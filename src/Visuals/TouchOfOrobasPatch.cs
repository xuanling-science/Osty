using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using Osty.Relics;

namespace Osty.Visuals;

[HarmonyPatch(typeof(TouchOfOrobas))]
internal static class TouchOfOrobasPatch
{
    [HarmonyPatch("RefinementUpgrades", MethodType.Getter)]
    [HarmonyPostfix]
    private static void RegisterStarterUpgrade(ref Dictionary<ModelId, RelicModel> __result)
    {
        var upgraded = ModelDb.Relic<SoulfirePhalanxCore>();
        __result[ModelDb.Relic<PhalanxCore>().Id] = upgraded;
        __result[ModelDb.Relic<OverclockedBoneCore>().Id] = upgraded;
    }

    [HarmonyPatch(nameof(TouchOfOrobas.GetUpgradedStarterRelic))]
    [HarmonyPostfix]
    private static void GuardAgainstCirclet(RelicModel starterRelic, ref RelicModel __result)
    {
        if (starterRelic is PhalanxCore or OverclockedBoneCore && __result is not SoulfirePhalanxCore)
            __result = ModelDb.Relic<SoulfirePhalanxCore>().ToMutable();
    }
}
