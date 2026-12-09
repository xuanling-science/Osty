using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using Osty.Mechanics;

namespace Osty.Visuals;

internal sealed class OstyGripHandControl
{
    private static readonly Color Teal = new("3CD6B8");
    private static readonly Color Ivory = new("FFF7E0");
    private static readonly Color Purple = new("B56BFF");
    // The Fool's arrow strip begins 206 units above and ends 10 units above the energy origin.
    private static readonly Vector2 HudOffset = new(-96, -212);
    private static readonly Vector2 HudSize = new(244, 228);
    private static readonly Vector2 RenderPadding = new(22, 32);
    private const float HudScale = 0.86f;
    private const string FlameShaderPath = "res://Osty/shaders/grip_hand_flame.gdshader";

    private readonly record struct BonePiece(string Art, Vector2 Offset, Vector2 Size, float Angle);

    private static readonly BonePiece[] PalmBones =
    [
        new("indexB", new(-30, -12), new(15, 35), -23),
        new("middleA", new(-13, -15), new(17, 40), -9),
        new("middleB", new(6, -16), new(16, 41), 5),
        new("ringB", new(24, -13), new(16, 36), 17),
        new("knuckle3", new(37, 1), new(13, 23), 24),
        new("knuckle1", new(-26, 13), new(24, 24), -16),
        new("knuckle2", new(-7, 14), new(22, 23), 11),
        new("knuckle1", new(16, 13), new(24, 21), 66),
        new("knuckle3", new(-18, 29), new(23, 13), 12),
        new("wrist", new(3, 30), new(23, 15), -13),
        new("knuckle4", new(21, 27), new(15, 12), 19)
    ];

    private sealed class Finger(string[] segments, float length, float width)
    {
        public readonly string[] Segments = segments;
        public readonly float Length = length;
        public readonly float Width = width;
        public CardModel? Card;
        public Tween? CurlTween;
        public Tween? LayoutTween;
        public float Angle;
        public float Curl;
        public float Scale;
        public Color Fire = Teal;
    }

    private readonly Finger[] _fingers =
    [
        new(["thumbA", "thumbB"], 77, 23),
        new(["indexA", "indexB", "indexC"], 106, 21),
        new(["middleA", "middleB", "middleC"], 122, 21),
        new(["ringA", "ringB", "ringC"], 107, 19),
        new(["pinkyA", "middleB", "pinkyC"], 82, 16)
    ];
    private readonly Control _view;
    private readonly Control _bones;
    private readonly ShaderMaterial _flame;
    private readonly CardGripOverlayHelper _overlays = new();
    private readonly CardDebtChainVisualHelper _debtVisuals = new();
    private SceneTree? _tree;
    private int _cap = 3;
    private int _count;
    private float _time;
    private float _flamePulse;
    private float _flick;
    private float _tooltipRefresh;
    private bool _hovered;
    private string _shownTip = "";

    public Player Player { get; }
    public bool IsActive => GodotObject.IsInstanceValid(_view) && _view.IsInsideTree();

    public OstyGripHandControl(Control energyCounter, Player player)
    {
        Player = player;
        _view = new Control
        {
            Name = "GripHand", Position = HudOffset, Size = HudSize, Scale = Vector2.One * HudScale,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        var viewport = new SubViewport
        {
            Name = "BoneSilhouette",
            Size = (Vector2I)(HudSize + RenderPadding * 2),
            Disable3D = true,
            TransparentBg = true,
            GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
        };
        _bones = new Control { Position = RenderPadding, Size = HudSize, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bones.Draw += Draw;
        viewport.AddChild(_bones);
        _view.AddChild(viewport);

        _flame = new ShaderMaterial { Shader = GD.Load<Shader>(FlameShaderPath) };
        _view.AddChild(new TextureRect
        {
            Name = "BlueGhostflame", Position = -RenderPadding, Size = viewport.Size,
            Texture = viewport.GetTexture(), Material = _flame, MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
        });

        _view.MouseEntered += () => { _hovered = true; RefreshTooltip(); };
        _view.MouseExited += HideTooltip;
        _view.VisibilityChanged += () => { if (!_view.IsVisibleInTree()) HideTooltip(); };
        _view.Ready += Ready;
        _view.TreeExiting += Detach;
        energyCounter.AddChild(_view);
    }

    private void Ready()
    {
        for (int slot = 0; slot < _cap; slot++)
        {
            var finger = FingerAt(slot, _cap);
            finger.Scale = 1;
            finger.Angle = SpreadAngle(slot, _cap);
        }
        _tree = _view.GetTree();
        _tree.ProcessFrame += Refresh;
    }

    private void Detach()
    {
        if (_tree is not null)
            _tree.ProcessFrame -= Refresh;
        _tree = null;
        _debtVisuals.Detach();
        HideTooltip();
    }

    private void Refresh()
    {
        float delta = (float)_view.GetProcessDeltaTime();
        var state = GripTossService.ExistingState(Player.Creature);
        bool viewingPile = NCapstoneContainer.Instance?.CurrentCapstoneScreen is NCardPileScreen;
        _view.Visible = !viewingPile;
        _overlays.Refresh(viewingPile ? null : state);
        _debtVisuals.Refresh(Player, _time);
        int cap = state?.EffectiveGripCap ?? 3;
        if (cap != _cap)
            UpdateFingerLayout(cap);
        _count = state?.Count ?? 0;
        int occupied = 0;
        for (int i = 0; i < _cap; i++)
        {
            var finger = FingerAt(i, _cap);
            CardModel? current = null;
            if (state is not null)
            {
                // The HUD compacts occupied slots so the fingers always curl left to right.
                while (occupied < state.EffectiveGripCap && state.FingerSlots[occupied] is null)
                    occupied++;
                if (occupied < state.EffectiveGripCap)
                    current = state.FingerSlots[occupied++];
            }
            if (current != finger.Card)
                Bend(finger, current);
        }

        _time += delta;
        _flamePulse = Mathf.MoveToward(_flamePulse, 0, delta * 3.4f);
        _flame.SetShaderParameter("intensity", 0.85f + 0.15f * _count / _cap + 0.33f * _flamePulse);
        _flick = Mathf.MoveToward(_flick, 0, delta * 4f);
        _tooltipRefresh -= delta;
        if (_hovered && _tooltipRefresh <= 0)
            RefreshTooltip();
        _bones.QueueRedraw();
    }

    // The first three digits are index through ring. Capacity adds the thumb, then the pinky.
    private Finger FingerAt(int slot, int cap) => _fingers[slot + (cap == 3 ? 1 : 0)];

    private static float SpreadAngle(int slot, int cap)
    {
        float left = cap == 3 ? -29 : -57;
        float right = cap == 5 ? 57 : 37;
        return Mathf.DegToRad(Mathf.Lerp(left, right, (float)slot / (cap - 1)));
    }

    private void UpdateFingerLayout(int cap)
    {
        for (int slot = 0; slot < cap; slot++)
        {
            var finger = FingerAt(slot, cap);
            float angle = SpreadAngle(slot, cap);
            finger.LayoutTween?.Kill();
            finger.LayoutTween = _view.CreateTween();
            if (finger.Scale > 0)
            {
                finger.LayoutTween.TweenMethod(Callable.From<float>(value => finger.Angle = value), finger.Angle, angle, 0.26)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            }
            else
            {
                finger.Angle = angle;
                finger.LayoutTween.TweenMethod(Callable.From<float>(value => finger.Scale = value), 0f, 1f, 0.28)
                    .SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
                _flamePulse = 1;
            }
        }
        foreach (var finger in _fingers)
        {
            if ((finger == _fingers[0] && cap == 3) || (finger == _fingers[4] && cap < 5))
            {
                finger.LayoutTween?.Kill();
                finger.CurlTween?.Kill();
                finger.Card = null;
                finger.Scale = 0;
                finger.Curl = 0;
            }
        }
        _cap = cap;
    }

    private void Bend(Finger finger, CardModel? current)
    {
        bool wasClosed = finger.Card is not null;
        finger.Card = current;
        if (current is not null)
            finger.Fire = TypeColor(GripTossService.TossType(current));
        if (wasClosed && current is not null)
            return;
        finger.CurlTween?.Kill();
        finger.CurlTween = _view.CreateTween();
        if (current is not null)
        {
            _flamePulse = Mathf.Max(_flamePulse, 0.6f);
            finger.CurlTween.TweenMethod(Callable.From<float>(value => finger.Curl = value), finger.Curl, 1f, 0.18)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        }
        else
        {
            _flamePulse = 1f;
            _flick = 1f;
            finger.CurlTween.TweenMethod(Callable.From<float>(value => finger.Curl = value), finger.Curl, 0f, 0.16)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }

    public void Retained(CardModel card)
    {
        var finger = _fingers.FirstOrDefault(f => f.Card == card);
        if (finger is null)
            return;
        _flamePulse = Mathf.Max(_flamePulse, 0.42f);
        finger.CurlTween?.Kill();
        finger.CurlTween = _view.CreateTween();
        var motion = Callable.From<float>(value => finger.Curl = value);
        finger.CurlTween.TweenMethod(motion, finger.Curl, 0.72f, 0.08);
        finger.CurlTween.TweenMethod(motion, 0.72f, 1f, 0.12).SetTrans(Tween.TransitionType.Back);
    }

    private void Draw()
    {
        var palm = new Vector2(HudSize.X * 0.5f, 180f + 3f * Mathf.Sin(_time * Mathf.Tau / 2.8f));
        float pitch = -Mathf.Sin(_flick * Mathf.Pi) * 0.09f;
        foreach (var bone in PalmBones)
        {
            _bones.DrawSetTransform(palm + bone.Offset.Rotated(pitch), pitch + Mathf.DegToRad(bone.Angle));
            DrawPart(bone.Art, Vector2.Zero, bone.Size, Ivory);
        }
        for (int slot = 0; slot < _cap; slot++)
            DrawFinger(palm, pitch, FingerAt(slot, _cap), slot);
        _bones.DrawSetTransform(Vector2.Zero);
    }

    private void DrawFinger(Vector2 palm, float pitch, Finger finger, int slot)
    {
        if (finger.Scale <= 0)
            return;
        float curl = Mathf.Clamp(finger.Curl, 0, 1);
        float spread = finger.Angle;
        var center = new Vector2(Mathf.Sin(spread) * 60f, -12f - Mathf.Cos(spread) * 39f);
        var joint = palm + center.Rotated(pitch) + new Vector2(0, 7f * curl);
        float openAngle = spread * 0.68f + pitch + Mathf.Sin(_time * 2.24f + slot) * 0.025f * (1 - curl);
        float foldDirection = spread < 0 ? 1 : -1;
        float width = finger.Width * finger.Scale;
        for (int index = 0; index < finger.Segments.Length; index++)
        {
            bool last = index == finger.Segments.Length - 1;
            float fraction = index == 0 ? 0.46f : last ? 0.25f : 0.29f;
            if (finger.Segments.Length == 2 && last)
                fraction = 0.42f;
            float length = finger.Length * fraction * finger.Scale * (1f - curl * (index == 0 ? 0.4f : 0.12f));
            float turn = index == 0 ? 0.17f : last ? 2.28f : 1.16f;
            float angle = openAngle + foldDirection * curl * turn;
            _bones.DrawSetTransform(joint, angle);
            DrawPart(finger.Segments[index], new Vector2(0, -length * 0.5f),
                new Vector2(width * (1f - index * 0.11f), length), Ivory.Lerp(finger.Fire, last ? 0.38f * curl : 0));
            joint += Vector2.Up.Rotated(angle) * (length + 3.5f * finger.Scale);
        }
    }

    private void DrawPart(string name, Vector2 position, Vector2 size, Color tint)
    {
        if (OstyHandAtlas.Get(name) is { } texture)
            _bones.DrawTextureRect(texture, new Rect2(position - size / 2f, size), false, tint);
    }

    internal static Color TypeColor(CardType type) => type switch
    {
        CardType.Attack => Ivory,
        CardType.Skill => Teal,
        _ => Purple
    };

    private void RefreshTooltip()
    {
        _tooltipRefresh = 0.15f;
        var state = GripTossService.ExistingState(Player.Creature);
        var title = Format("GRIP_HUD_TITLE", ("Count", _count), ("Cap", _cap));
        var growth = Format("GRIP_HUD_GROW", ("Count", _count)).GetFormattedText();
        int extraBonus = state?.ExtraGripCapTossDamageBonus ?? 0;
        var extraLine = extraBonus > 0
            ? Format("GRIP_HUD_EXTRA_DAMAGE", ("Bonus", extraBonus)).GetFormattedText()
            : Format("GRIP_HUD_EXTRA_HINT").GetFormattedText();
        var cardLines = (state?.GrippedCards() ?? []).Select(card =>
            Format("GRIP_HUD_CARD", ("Card", card.Title), ("Damage", GripTossService.PreviewTossDamage(card))).GetFormattedText());
        var use = Format(state?.SpecialCardTossDrewThisTurn == true ? "GRIP_HUD_USED" : "GRIP_HUD_READY").GetFormattedText();
        string body = string.Join("\n", new[] { growth, extraLine }.Concat(cardLines).Append(use));
        string signature = title.GetFormattedText() + body;
        if (signature == _shownTip)
            return;
        _shownTip = signature;
        NHoverTipSet.Remove(_view);
        var tooltip = NHoverTipSet.CreateAndShow(_view, new HoverTip(title, body));
        var at = _view.GlobalPosition + new Vector2(0, 26);
        tooltip?.SetAlignment(new Rect2(at, new Vector2(_view.GetGlobalRect().Size.X + 14, 0)), HoverTipAlignment.Right);
    }

    private void HideTooltip()
    {
        _hovered = false;
        _shownTip = "";
        NHoverTipSet.Remove(_view);
    }

    private static LocString Format(string key, params (string Name, object Value)[] variables)
    {
        var loc = new LocString("gameplay_ui", $"OSTY-{key}");
        foreach (var (name, value) in variables)
        {
            if (value is int number)
                loc.Add(name, number);
            else
                loc.Add(name, (string)value);
        }
        return loc;
    }
}
