using Godot;

namespace Osty.Powers;

public sealed class OssuaryDecreePower() : BoneDebtPower("ossuary_decree")
{
    public override string CustomPackedIconPath
    {
        get
        {
            string primary = "res://Osty/items/ossuary_decree.res";
            if (ResourceLoader.Exists(primary))
                return primary;
            string fallback = "res://Osty/items/bone_creditor.res";
            return ResourceLoader.Exists(fallback) ? fallback : "res://images/powers/plating_power.png";
        }
    }
}
