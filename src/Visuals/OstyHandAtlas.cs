using System.Collections.Generic;
using Godot;

namespace Osty.Visuals;

// Regions in the installed v0.114.0 Osty atlas. The pack ships only the layout, so the textures
// come from the player's local game. Spine rotates packed regions 90 degrees counterclockwise.
internal static class OstyHandAtlas
{
    private const string AtlasPath = "res://animations/monsters/osty/osty.png";
    private static Dictionary<string, Texture2D>? _pieces;

    public static Texture2D? Get(string name)
    {
        _pieces ??= LoadPieces();
        return _pieces.GetValueOrDefault(name);
    }

    private static Dictionary<string, Texture2D> LoadPieces()
    {
        var pieces = new Dictionary<string, Texture2D>();
        if (GD.Load<Texture2D>(AtlasPath)?.GetImage() is not { } image)
            return pieces;
        Add("wrist", 602, 10, 80, 60, true);
        Add("knuckle1", 928, 74, 52, 58);
        Add("knuckle2", 1083, 14, 41, 39, true);
        Add("knuckle3", 1124, 28, 27, 32, true);
        Add("knuckle4", 664, 5, 19, 24);
        Add("indexA", 873, 74, 58, 53, true);
        Add("indexB", 408, 4, 69, 61, true);
        Add("indexC", 811, 71, 61, 60, true);
        Add("middleA", 982, 78, 54, 44, true);
        Add("middleB", 571, 16, 29, 65);
        Add("middleC", 664, 31, 28, 59);
        Add("ringA", 757, 69, 63, 52, true);
        Add("ringB", 227, 2, 68, 50, true);
        Add("ringC", 471, 15, 66, 66);
        Add("thumbA", 757, 4, 43, 63);
        Add("thumbB", 1028, 78, 27, 54);
        Add("pinkyA", 539, 15, 66, 30, true);
        Add("pinkyC", 1106, 92, 49, 40);
        return pieces;

        void Add(string name, int x, int y, int width, int height, bool rotated = false)
        {
            var region = image.GetRegion(new Rect2I(x, y, rotated ? height : width, rotated ? width : height));
            if (rotated)
                region.Rotate90(ClockDirection.Clockwise);
            pieces.Add(name, ImageTexture.CreateFromImage(region));
        }
    }
}
