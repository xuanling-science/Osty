using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Osty.Visuals;

internal static class OstyTossVisual
{
    public readonly record struct Origin(Vector2 Position, Texture2D? Art);

    public static Origin? Capture(CardModel card, Creature owner)
    {
        if (NCombatRoom.Instance is not { } room || DisplayServer.GetName() == "headless")
            return null;
        var node = NCard.FindOnTable(card);
        Vector2 start = room.GetCreatureNode(owner)?.VfxSpawnPosition ?? Vector2.Zero;
        return new Origin(node?.GetGlobalRect().GetCenter() ?? start, card.Portrait);
    }

    public static void Retained(Creature owner, CardModel card)
    {
        if (OstyEnergyCounterControl.ActiveHand is { } hand && hand.Player.Creature == owner)
            hand.Retained(card);
    }

    public static void Throw(Origin? origin, IReadOnlyList<Creature> targets, CardType type)
    {
        if (origin is not { } start || NCombatRoom.Instance is not { } room)
            return;
        Control layer = room.CombatVfxContainer;
        Transform2D local = layer.GetGlobalTransform().AffineInverse();
        foreach (var target in targets)
        {
            if (room.GetCreatureNode(target) is { } node)
                _ = new OstyTossProjectile(layer, local * start.Position, local * node.VfxSpawnPosition,
                    start.Art, OstyGripHandControl.TypeColor(type));
        }
    }
}

internal sealed class OstyTossProjectile
{
    private readonly Node2D _view = new();
    private readonly Vector2 _start;
    private readonly Vector2 _end;
    private readonly Texture2D? _art;
    private readonly Color _tint;
    private readonly SceneTree _tree;
    private float _elapsed;

    public OstyTossProjectile(Control layer, Vector2 start, Vector2 end, Texture2D? art, Color tint)
    {
        _start = start;
        _end = end;
        _art = art;
        _tint = tint;
        _tree = layer.GetTree();
        _tree.ProcessFrame += Advance;
        _view.TreeExiting += () => _tree.ProcessFrame -= Advance;
        _view.Draw += Draw;
        layer.AddChild(_view);
    }

    private Vector2 At(float t) => _start.Lerp(_end, t) + Vector2.Up * (110 * 4 * t * (1 - t));

    private void Advance()
    {
        _elapsed += (float)_view.GetProcessDeltaTime();
        if (_elapsed > 0.36f)
            _view.QueueFree();
        else
            _view.QueueRedraw();
    }

    private void Draw()
    {
        float progress = Mathf.Min(1f, _elapsed / 0.23f);
        Vector2 at = At(progress);
        for (int i = 1; i <= 7; i++)
        {
            float from = Mathf.Max(0, progress - i * 0.024f);
            float to = Mathf.Max(0, progress - (i - 1) * 0.024f);
            _view.DrawLine(At(from), At(to), _tint with { A = (8 - i) * (1f - progress * 0.65f) / 8f }, 11 - i, true);
        }
        if (progress >= 1)
        {
            float fade = 1f - Mathf.Clamp((_elapsed - 0.23f) / 0.13f, 0, 1);
            _view.DrawArc(at, 8 + 32 * (1 - fade), 0, Mathf.Tau, 22, _tint with { A = fade }, 3, true);
            return;
        }
        _view.DrawSetTransform(at, progress * Mathf.Tau * 1.35f);
        _view.DrawRect(new Rect2(-26, -35, 52, 70), new Color("161224"));
        _view.DrawRect(new Rect2(-25, -34, 50, 68), _tint, false, 3f);
        if (_art is not null)
            _view.DrawTextureRect(_art, new Rect2(-21, -28, 42, 39), false);
        _view.DrawLine(new Vector2(-12, 21), new Vector2(12, 21), _tint, 3, true);
    }
}
