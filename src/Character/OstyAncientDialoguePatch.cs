using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ancients;
using MegaCrit.Sts2.Core.Models;

namespace Osty.Character;

[HarmonyPatch(typeof(AncientDialogueSet), nameof(AncientDialogueSet.GetValidDialogues))]
internal static class OstyAncientDialoguePatch
{
    private static bool Prefix(AncientDialogueSet __instance, ModelId characterId, int charVisits,
        ref IEnumerable<AncientDialogue> __result)
    {
        if (characterId != ModelDb.Character<Ribwright>().Id ||
            !__instance.CharacterDialogues.TryGetValue(characterId.Entry, out var dialogues))
            return true;

        // BaseLib loads the scripts from ancients.json.
        // Visits 0/1/2 play scripts 0/1/2 in order; visits >= 3 pick randomly from all repeating ('r') scripts.
        AncientDialogue[] matching;
        if (charVisits >= 0 && charVisits < 3 && charVisits < dialogues.Count)
        {
            matching = [dialogues[charVisits]];
        }
        else
        {
            matching = dialogues.Where(dialogue => dialogue.IsRepeating).ToArray();
        }
        if (matching.Length == 0)
            matching = dialogues.Where(dialogue => dialogue.VisitIndex == charVisits).ToArray();
        if (matching.Length == 0)
            return true;

        __result = matching;
        return false;
    }
}
