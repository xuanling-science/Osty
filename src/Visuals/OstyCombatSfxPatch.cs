using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Powers;
using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;

namespace Osty.Visuals;

[HarmonyPatch(typeof(CreatureCmd), "ApplyDamageResults")]
internal static class OstyCombatSfxPatch
{
    private static void Prefix(DamageResults results)
    {
        foreach (DamageResult result in results.AllResults())
        {
            if (result.Receiver.Player?.Character is not Ribwright)
                continue;

            int boneAbsorbed = result.Receiver.GetPower<BoneMassPower>()?.PendingAbsorption ?? 0;
            bool hpHit = result.UnblockedDamage > 0 && !result.Props.HasFlag(ValueProp.Unblockable);
            int totalImpact = boneAbsorbed + (hpHit ? result.UnblockedDamage : 0);
            if (totalImpact > 0)
                SfxCmd.PlayDamage(ModelDb.Monster<VanillaOsty>(), totalImpact);
        }
    }
}
