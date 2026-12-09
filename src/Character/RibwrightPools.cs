using BaseLib.Abstracts;
using Godot;

namespace Osty.Character;

public sealed class RibwrightCardPool : CustomCardPoolModel
{
    public override string Title => "ribwright";
    public override string CardFrameMaterialPath => "card_frame_pink";
    public override Color DeckEntryCardColor => new("CD4EED");
    public override Color EnergyOutlineColor => new("803367");
    public override string EnergyColorName => "necrobinder";
    public override bool IsColorless => false;
}

public sealed class RibwrightRelicPool : CustomRelicPoolModel
{
    public override string EnergyColorName => "necrobinder";
    public override Color LabOutlineColor => Ribwright.CollectibleOutlineColor;
}

public sealed class RibwrightPotionPool : CustomPotionPoolModel
{
    public override string EnergyColorName => "necrobinder";
    public override Color LabOutlineColor => Ribwright.CollectibleOutlineColor;
}
