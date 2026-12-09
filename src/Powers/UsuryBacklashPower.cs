using Godot;

namespace Osty.Powers;

public abstract class BoneDebtPower(string icon) : OstyBuff
{
    public override string CustomPackedIconPath
    {
        get
        {
            string primary = $"res://Osty/items/{icon}.res";
            return ResourceLoader.Exists(primary) ? primary : "res://images/powers/plating_power.png";
        }
    }
}

public sealed class UsuryBacklashPower() : BoneDebtPower("usury_backlash");
