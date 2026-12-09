using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace Osty.Character;

internal static class OstyPortraitRendering
{
    public static void Queue()
    {
        if (DisplayServer.GetName() != "headless")
            Callable.From(Attach).CallDeferred();
    }

    private static void Attach()
    {
        if (NGame.Instance is not { } game)
            return;

        var scene = GD.Load<PackedScene>("res://Osty/scenes/osty_portrait_renderer.tscn");
        game.AddChild(scene.Instantiate());
    }
}
