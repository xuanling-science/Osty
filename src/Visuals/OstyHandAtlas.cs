using Godot;

namespace Osty.Visuals;

internal static class OstyHandAtlas
{
    private const string AtlasPath = "res://Osty/icons/osty_grip_parts.ctex";
    internal const int Palm = 0;
    internal const int Wrist = 1;
    internal const int Thumb = 2;
    internal const int Index = 5;
    internal const int Middle = 9;
    internal const int Ring = 13;
    internal const int Pinky = 17;
    private const int Columns = 7;
    private const int PartCount = 21;
    private static readonly Vector2 TileSize = new(96, 144);
    private static AtlasTexture[]? _parts;

    public static Texture2D Get(int part)
    {
        _parts ??= LoadParts();
        return _parts[part];
    }

    private static AtlasTexture[] LoadParts()
    {
        var atlas = GD.Load<Texture2D>(AtlasPath);
        var parts = new AtlasTexture[PartCount];
        for (int index = 0; index < parts.Length; index++)
        {
            parts[index] = new AtlasTexture
            {
                Atlas = atlas,
                Region = new Rect2(new Vector2(index % Columns, index / Columns) * TileSize, TileSize),
                FilterClip = true
            };
        }
        return parts;
    }
}
