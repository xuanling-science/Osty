using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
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
    private static readonly Vector2 RenderPadding = new(38, 52);
    private const float HudScale = 0.86f;
    private const int RenderScale = 2;
    private const string FlameShaderPath = "res://Osty/shaders/grip_hand_flame.gdshader";

    private sealed class Finger(int firstPart, Vector2 root, Vector2[] segments)
    {
        public readonly int FirstPart = firstPart;
        public readonly Vector2 Root = root;
        public readonly Vector2[] Segments = segments;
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
        new(OstyHandAtlas.Thumb, new(-36, 1), [new(19, 32), new(14, 22), new(13, 29)]),
        new(OstyHandAtlas.Index, new(-27, -29), [new(19, 35), new(15, 26), new(13, 21), new(12, 27)]),
        new(OstyHandAtlas.Middle, new(-4, -34), [new(19, 36), new(16, 31), new(15, 24), new(14, 31)]),
        new(OstyHandAtlas.Ring, new(20, -31), [new(17, 34), new(14, 25), new(13, 21), new(12, 27)]),
        new(OstyHandAtlas.Pinky, new(36, -17), [new(15, 30), new(12, 20), new(10, 15), new(10, 23)])
    ];
    private readonly Control _view;
    private readonly SubViewport _viewport;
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
        var renderSize = HudSize + RenderPadding * 2;
        _viewport = new SubViewport
        {
            Name = "BoneSilhouette",
            Size = (Vector2I)(renderSize * RenderScale),
            Disable3D = true,
            TransparentBg = true,
            GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
        };
        _bones = new Control
        {
            Position = RenderPadding, Size = HudSize, MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear
        };
        _bones.Draw += Draw;
        _viewport.AddChild(_bones);
        _view.AddChild(_viewport);

        _flame = new ShaderMaterial { Shader = GD.Load<Shader>(FlameShaderPath) };
        _flame.SetShaderParameter("render_scale", (float)RenderScale);
        _view.AddChild(new TextureRect
        {
            Name = "BlueGhostflame", Position = -RenderPadding, Size = renderSize,
            Texture = _viewport.GetTexture(), Material = _flame, MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, TextureFilter = CanvasItem.TextureFilterEnum.Linear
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
        _viewport.CanvasTransform = Transform2D.Identity.Scaled(Vector2.One * RenderScale);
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
        _overlays.Clear();
        _debtVisuals.Detach();
        HideTooltip();
    }

    private void Refresh()
    {
        float delta = (float)_view.GetProcessDeltaTime();
        var state = GripTossService.ExistingState(Player.Creature);
        bool combatEnded = !CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding;
        bool capstoneOpen = NCapstoneContainer.Instance?.InUse == true;
        bool overlayOpen = NOverlayStack.Instance is { ScreenCount: > 0 } overlays &&
            overlays.Peek() is CanvasItem { Visible: true };
        bool mapOpen = NMapScreen.Instance?.IsOpen == true;
        bool hideCombatOverlay = combatEnded || capstoneOpen || overlayOpen || mapOpen;
        _view.Visible = !hideCombatOverlay;
        _overlays.Refresh(hideCombatOverlay ? null : state);
        _debtVisuals.Refresh(combatEnded ? null : Player, _time, hideTemporarily: !combatEnded && hideCombatOverlay);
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
        float left = cap == 3 ? -15 : -58;
        float right = cap == 5 ? 37 : 18;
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
        var palm = new Vector2(HudSize.X * 0.5f, 170f + 3f * Mathf.Sin(_time * Mathf.Tau / 2.8f));
        float pitch = -Mathf.Sin(_flick * Mathf.Pi) * 0.09f;
        _bones.DrawSetTransform(palm, pitch);
        DrawPart(OstyHandAtlas.Palm, Vector2.Zero, new Vector2(89, 70), Colors.White);
        DrawPart(OstyHandAtlas.Wrist, new Vector2(-2, 44), new Vector2(40, 17), Colors.White);
        for (int slot = 0; slot < _cap; slot++)
        {
            var finger = FingerAt(slot, _cap);
            if (finger.Curl < 0.25f)
                DrawFinger(palm, pitch, finger, slot);
        }
        // A closing finger moves in front of the palm and its open neighbors.
        for (int slot = 0; slot < _cap; slot++)
        {
            var finger = FingerAt(slot, _cap);
            if (finger.Curl >= 0.25f)
                DrawFinger(palm, pitch, finger, slot);
        }
        _bones.DrawSetTransform(Vector2.Zero);
    }

    private void DrawFinger(Vector2 palm, float pitch, Finger finger, int slot)
    {
        if (finger.Scale <= 0)
            return;
        float curl = Mathf.Clamp(finger.Curl, 0, 1);
        var joint = palm + finger.Root.Rotated(pitch);
        float openAngle = finger.Angle + pitch + Mathf.Sin(_time * 2.24f + slot) * 0.025f * (1 - curl);
        var forward = Vector2.Up.Rotated(openAngle);
        bool thumb = finger.FirstPart == OstyHandAtlas.Thumb;
        for (int index = 0; index < finger.Segments.Length; index++)
        {
            bool last = index == finger.Segments.Length - 1;
            float closedLength = index == 0 ? 0.56f : last ? 0.73f : 0.69f;
            Vector2 direction;
            float visibleLength;
            if (thumb)
            {
                var towardPalm = (-finger.Root).Normalized().Rotated(pitch);
                direction = forward.Slerp(towardPalm.Rotated(-0.72f + index * 0.63f), curl);
                visibleLength = Mathf.Lerp(1f, closedLength, curl);
            }
            else
            {
                // The raised root stays above the palm. The other bones turn toward the
                // camera, foreshorten, then point down the same vertical finger lane.
                var closed = new Vector2(-finger.Root.X * 0.0045f, index == 0 ? -1f : 1f)
                    .Normalized().Rotated(pitch);
                var projection = forward.Lerp(closed * closedLength, curl);
                visibleLength = projection.Length();
                direction = visibleLength > 0.001f ? projection / visibleLength : closed;
                visibleLength = Mathf.Max(0.18f, visibleLength);
            }
            var size = finger.Segments[index] * finger.Scale;
            size.X *= 1.12f * Mathf.Lerp(1f, last ? 1.65f : 1.52f, curl);
            size.Y *= visibleLength;
            float rotation = direction.Angle() + Mathf.Pi / 2f;
            var center = new Vector2(0, -size.Y * 0.5f);
            int part = finger.FirstPart + index;
            if (curl >= 0.25f)
            {
                // The contact shadow separates the foreshortened bone from the ivory palm.
                _bones.DrawSetTransform(joint + new Vector2(1.5f, 4f) * curl, rotation);
                DrawPart(part, center, size + new Vector2(4f, 3f) * curl,
                    new Color(0.17f, 0.12f, 0.22f, 0.76f * curl * curl));
            }
            _bones.DrawSetTransform(joint, rotation);
            DrawPart(part, center, size, Colors.White.Lerp(finger.Fire, last ? 0.24f * curl : 0f));
            joint += direction * (size.Y + 2.1f * finger.Scale);
        }
    }

    private void DrawPart(int part, Vector2 position, Vector2 size, Color tint)
    {
        _bones.DrawTextureRect(OstyHandAtlas.Get(part), new Rect2(position - size / 2f, size), false, tint);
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
        int growCount = state?.TurnEndGrippedCount ?? _count;
        var title = Format("GRIP_HUD_TITLE", ("Count", _count), ("Cap", _cap));
        var growth = Format("GRIP_HUD_GROW", ("Count", growCount)).GetFormattedText();
        int extraBonus = state?.ExtraGripCapTossDamageBonus ?? 0;
        var extraLine = extraBonus > 0
            ? Format("GRIP_HUD_EXTRA_DAMAGE", ("Bonus", extraBonus)).GetFormattedText()
            : Format("GRIP_HUD_EXTRA_HINT").GetFormattedText();
        var use = Format(state?.SpecialCardTossDrewThisTurn == true ? "GRIP_HUD_USED" : "GRIP_HUD_READY").GetFormattedText();
        var lines = new System.Collections.Generic.List<string> { growth, extraLine };
        if (state?.HasCocoonInHand == true)
            lines.Add(Format("GRIP_HUD_COCOON").GetFormattedText());
        lines.Add(use);
        string body = string.Join("\n", lines);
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
