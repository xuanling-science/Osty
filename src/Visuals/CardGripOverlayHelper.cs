using System.Collections.Generic;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Osty.Mechanics;

namespace Osty.Visuals;

internal sealed class CardGripOverlayHelper
{
    private const string OverlayName = "OstyGripOverlay";
    private static readonly Color Teal = new("3CD6B8");
    private static readonly StyleBoxFlat Edge = new()
    {
        DrawCenter = false, BorderColor = Teal with { A = 0.69f },
        BorderWidthLeft = 3, BorderWidthRight = 3, BorderWidthTop = 3, BorderWidthBottom = 3,
        CornerRadiusTopLeft = 21, CornerRadiusTopRight = 21, CornerRadiusBottomLeft = 21, CornerRadiusBottomRight = 21,
        ShadowColor = Teal with { A = 0.42f }, ShadowSize = 9
    };
    private readonly HashSet<Control> _lastFrame = [];
    private readonly HashSet<Control> _currentFrame = [];

    public void Refresh(GripTossCombatState? state)
    {
        var hand = NPlayerHand.Instance;
        if (state is not null && hand is not null)
        {
            foreach (var holder in hand.ActiveHolders)
            {
                if (holder.CardNode is not { Model: { } card } node)
                    continue;
                bool gripped = GripTossService.IsGripped(card);
                int bonus = GripTossService.CoatBonus(card);
                if (!gripped && bonus == 0)
                    continue;

                var container = node.GetNode<Control>("CardContainer");
                var overlay = container.GetNodeOrNull<Control>(OverlayName) ?? Create(container);
                overlay.Show();
                overlay.GetNode<Panel>("Edge").Visible = gripped;
                overlay.GetNode<TextureRect>("Badge").Visible = gripped;
                var counter = overlay.GetNode<Label>("CoatBonus");
                counter.Visible = bonus > 0;
                if (bonus > 0)
                {
                    counter.Position = new Vector2(gripped ? 20 : -16, -234);
                    string text = $"+{bonus}";
                    if (counter.Text != text)
                        counter.Text = text;
                }
                _currentFrame.Add(overlay);
            }
        }

        foreach (var overlay in _lastFrame)
        {
            if (!_currentFrame.Contains(overlay) && GodotObject.IsInstanceValid(overlay))
                overlay.Hide();
        }
        _lastFrame.Clear();
        _lastFrame.UnionWith(_currentFrame);
        _currentFrame.Clear();
    }

    public void Clear() => Refresh(null);

    internal static void HideOnCard(NCard card)
    {
        if (card.GetNodeOrNull<Control>("CardContainer") is { } container)
            container.GetNodeOrNull<Control>(OverlayName)?.Hide();
    }

    private static Control Create(Control container)
    {
        var overlay = new Control { Name = OverlayName, MouseFilter = Control.MouseFilterEnum.Ignore };
        var edge = new Panel
        {
            Name = "Edge", Position = NCard.defaultSize * -0.5f + new Vector2(3, 3),
            Size = NCard.defaultSize - new Vector2(6, 6), MouseFilter = Control.MouseFilterEnum.Ignore
        };
        edge.AddThemeStyleboxOverride("panel", Edge);
        var badge = new TextureRect
        {
            Name = "Badge", Position = new Vector2(-26, -239), Size = new Vector2(52, 52),
            MouseFilter = Control.MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = GD.Load<Texture2D>("res://Osty/items/grip_claw_badge.res")
        };
        var label = new Label { Name = "CoatBonus", MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeColorOverride("font_color", new Color("A8FFF0"));
        label.AddThemeColorOverride("font_outline_color", new Color("161224"));
        label.AddThemeFontSizeOverride("font_size", 24);
        label.AddThemeConstantOverride("outline_size", 8);
        overlay.AddChild(edge);
        overlay.AddChild(badge);
        overlay.AddChild(label);
        container.AddChild(overlay);
        return overlay;
    }
}

[HarmonyPatch(typeof(NCard), nameof(NCard.OnFreedToPool))]
internal static class OstyCardPoolOverlayCleanupPatch
{
    private static void Postfix(NCard __instance)
    {
        CardGripOverlayHelper.HideOnCard(__instance);
        CardDebtChainVisualHelper.HideOnCard(__instance);
    }
}
