using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using Osty.Mechanics;

namespace Osty.Visuals;

/// <summary>
/// Full-screen overlay modal for "这是啥？扔了" (OstyBorrowedWallPunch):
/// - Chooser mode (Osty): uses official NPreviewCardHolder instances for native STS2 mouse & gamepad
///   hand navigation (D-pad/stick focus chain, MegaInput.select confirm, native hover tips & click SFX),
///   smooth edge-jitter-free hover hitbox cushioning, and Osty's pointing bone hand descending from above.
/// - Victim mode (Chosen Ally): displays their own live hand locked against combat input while mirroring
///   Osty's hovered card and pointing hand in real time, with out-of-order draw hover re-matching and
///   automatic UI unlock timeout protection.
/// Uses Godot C# signal subscriptions rather than virtual overrides because Osty.csproj does not use Godot.NET.Sdk.
/// </summary>
internal sealed class OstyAllyHandPeekScreen : Control, IOverlayScreen
{
    private const string PointHandTexturePath = "res://Osty/icons/osty_point.ctex";
    private const float HandContainerBottomMargin = 178f;
    private const float HoverLiftY = 58f;
    private const float HoverScale = 0.96f;
    private const float HoverHitboxSidePad = 14f;
    private const float HoverHitboxBottomPad = HoverLiftY + 18f;
    private const float HoverClearGraceSeconds = 0.045f;
    private const float HandVisualScale = 0.82f;
    private const float HandLingerDuration = 0.12f;
    private const float HandRetractY = -140f;
    private const float CardLerpSpeed = 14f;
    private const float HandExtendSpeed = 15f;
    private const float HandRetractSpeed = 10f;
    private const float CountdownDisplayThreshold = 10f;

    private static readonly Color HeaderTextColor = new("FFF4D2");
    private static readonly Color HeaderOutlineColor = new("161022");
    private static readonly Color IneligibleModulate = new(0.55f, 0.55f, 0.60f, 0.86f);
    private static readonly Color EligibleHoverTint = new(1.06f, 1.06f, 1.06f, 1f);

    private sealed class PeekCardSlot
    {
        public required CardModel Card { get; init; }
        public required Control Root { get; init; }
        public NPreviewCardHolder? Holder { get; init; }
        public NCard? CardNode { get; init; }
        public Control? Hitbox { get; set; }
        public Vector2 BaseHitboxPosition { get; set; }
        public Vector2 BaseHitboxSize { get; set; }
        public bool IsEligible { get; set; }
        public Vector2 TargetPosition { get; set; }
        public Vector2 TargetScale { get; set; } = Vector2.One * 0.8f;
        public float TargetRotationDeg { get; set; }
    }

    private readonly uint _choiceId;
    private readonly Player _osty;
    private readonly Player _ally;
    private readonly CardPile _allyHand;
    private readonly Func<CardModel, bool> _filter;
    private readonly bool _isChooser;
    private readonly Action? _onVictimTimeoutUnlock;
    private readonly string _baseHeaderText;
    private readonly TaskCompletionSource<CardModel?> _selectionTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly List<PeekCardSlot> _slots = [];
    private readonly Control _handContainer;
    private readonly Label _headerLabel;
    private readonly Control _handPivot;
    private readonly TextureRect _handTextureRect;
    private readonly Control? _victimBlocker;

    private SceneTree? _tree;
    private NControllerManager? _controllerManager;
    private PeekCardSlot? _hoveredSlot;
    private PeekCardSlot? _pendingClearSlot;
    private float _hoverClearGraceRemaining;
    private Control? _activeFallbackHoverTipOwner;
    private bool _cleanedUp;
    private bool _handInitialized;
    private bool _victimTimeoutTriggered;
    private float _time;
    private float _elapsedSeconds;
    private float _secondsSinceRemoteActivity;
    private int _lastDisplayedCountdown = -1;
    private float _lingerRemaining;
    private Vector2 _lastPointTarget;
    private float _lastPointRotation = Mathf.Pi;
    private bool _hasSentHover;
    private uint _lastSentCardIndex;

    // Victim-side cache so hover packets arriving slightly before dynamic card draw still lock on once the card enters hand.
    private bool _hasRemoteHoverTarget;
    private uint _remoteHoverCardIndex;

    public NetScreenType ScreenType => NetScreenType.CardSelection;
    public bool UseSharedBackstop => true;

    public Control? DefaultFocusedControl
    {
        get
        {
            if (!_isChooser)
                return _victimBlocker;

            var firstEligible = _slots.FirstOrDefault(s => s.IsEligible && s.Holder is not null && GodotObject.IsInstanceValid(s.Holder));
            if (firstEligible?.Holder is not null)
                return firstEligible.Holder;

            var firstAny = _slots.FirstOrDefault(s => s.Holder is not null && GodotObject.IsInstanceValid(s.Holder));
            return firstAny?.Holder ?? (Control)this;
        }
    }

    public Control? FocusedControlFromTopBar => DefaultFocusedControl;

    public OstyAllyHandPeekScreen(
        uint choiceId,
        Player osty,
        Player ally,
        Func<CardModel, bool> filter,
        bool isChooser,
        Action? onVictimTimeoutUnlock = null)
    {
        _choiceId = choiceId;
        _osty = osty;
        _ally = ally;
        _allyHand = PileType.Hand.GetPile(ally);
        _filter = filter;
        _isChooser = isChooser;
        _onVictimTimeoutUnlock = onVictimTimeoutUnlock;

        Name = isChooser ? "OstyAllyHandPeekChooser" : "OstyAllyHandPeekVictim";
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;

        string promptKey = isChooser ? "OSTY-PEEK_ALLY_CHOOSER_HEADER" : "OSTY-PEEK_ALLY_VICTIM_HEADER";
        _baseHeaderText = new LocString("gameplay_ui", promptKey).GetFormattedText();
        _headerLabel = new Label
        {
            Name = "PeekHeaderLabel",
            Text = _baseHeaderText,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 26
        };
        _headerLabel.AnchorLeft = 0.08f;
        _headerLabel.AnchorRight = 0.92f;
        _headerLabel.AnchorTop = 0.36f;
        _headerLabel.AnchorBottom = 0.46f;
        _headerLabel.OffsetLeft = 0f;
        _headerLabel.OffsetRight = 0f;
        _headerLabel.OffsetTop = 0f;
        _headerLabel.OffsetBottom = 0f;
        _headerLabel.AddThemeColorOverride("font_color", HeaderTextColor);
        _headerLabel.AddThemeColorOverride("font_outline_color", HeaderOutlineColor);
        _headerLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.55f));
        _headerLabel.AddThemeFontSizeOverride("font_size", 40);
        _headerLabel.AddThemeConstantOverride("outline_size", 10);
        _headerLabel.AddThemeConstantOverride("shadow_offset_x", 0);
        _headerLabel.AddThemeConstantOverride("shadow_offset_y", 4);
        AddChild(_headerLabel);

        _handContainer = new Control
        {
            Name = "AllyHandContainer",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 0f,
            OffsetRight = 0f,
            OffsetTop = -HandContainerBottomMargin,
            OffsetBottom = -HandContainerBottomMargin,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 10
        };
        AddChild(_handContainer);

        var pointTex = GD.Load<Texture2D>(PointHandTexturePath);
        Vector2 texSize = pointTex?.GetSize() ?? new Vector2(424f, 1200f);
        Vector2 fingertipLocal = new(texSize.X * 0.42f, texSize.Y * 0.025f);

        _handPivot = new Control
        {
            Name = "OstyPointHandPivot",
            Scale = Vector2.One * HandVisualScale,
            Rotation = Mathf.Pi,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 20
        };
        _handTextureRect = new TextureRect
        {
            Name = "OstyPointHandTexture",
            Texture = pointTex,
            Position = -fingertipLocal,
            Size = texSize,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _handPivot.AddChild(_handTextureRect);
        AddChild(_handPivot);

        if (!isChooser)
        {
            _victimBlocker = new Control
            {
                Name = "VictimInputBlocker",
                MouseFilter = MouseFilterEnum.Stop,
                FocusMode = FocusModeEnum.All,
                ZIndex = 30
            };
            _victimBlocker.SetAnchorsPreset(LayoutPreset.FullRect);
            _victimBlocker.GuiInput += OnVictimGuiInput;
            AddChild(_victimBlocker);
        }

        GuiInput += OnRootGuiInput;
        Ready += OnReady;
        Resized += OnResized;
        TreeExiting += OnTreeExiting;
    }

    public Task<CardModel?> WaitForSelectionAsync() => _selectionTcs.Task;

    public void AfterOverlayOpened()
    {
        SyncHandSlots(instant: true);
        EnsureHandInitialized();
    }

    public void AfterOverlayShown()
    {
        Visible = true;
        if (!_isChooser)
        {
            if (_victimBlocker is not null && GodotObject.IsInstanceValid(_victimBlocker))
                _victimBlocker.GrabFocus();
            return;
        }

        if (NControllerManager.Instance?.IsUsingDirectionalNavigation == true)
            FocusFirstEligibleCard();
        else if (GodotObject.IsInstanceValid(this))
            GrabFocus();
    }

    public void AfterOverlayHidden()
    {
        ClearFallbackHoverTips();
    }

    public void AfterOverlayClosed()
    {
        CleanupAndFree();
    }

    /// <summary>
    /// Updates the mirrored hover & pointing-hand target on the chosen ally's client.
    /// Caches the target index so out-of-order dynamic draws still match when the card arrives in hand.
    /// </summary>
    public void ApplyRemoteHover(bool hasHover, uint combatCardIndex)
    {
        if (_cleanedUp || _isChooser)
            return;

        _secondsSinceRemoteActivity = 0f;
        _hasRemoteHoverTarget = hasHover;
        _remoteHoverCardIndex = combatCardIndex;

        if (!hasHover)
        {
            SetHoveredSlot(null, broadcastIfChooser: false);
            return;
        }

        SetHoveredSlot(FindSlotByCombatCardIndex(combatCardIndex), broadcastIfChooser: false);
    }

    internal void CleanupAndFree()
    {
        if (_cleanedUp)
            return;
        _cleanedUp = true;

        UnsubscribeEvents();
        ClearFallbackHoverTips();
        ReleaseAllSlots();
        _selectionTcs.TrySetResult(null);

        if (GodotObject.IsInstanceValid(this))
            this.QueueFreeSafely();
    }

    private void OnReady()
    {
        if (_cleanedUp)
            return;

        _allyHand.ContentsChanged += OnAllyHandContentsChanged;
        _tree = GetTree();
        if (_tree is not null)
            _tree.ProcessFrame += OnProcessFrame;

        if (_isChooser)
        {
            _controllerManager = NControllerManager.Instance;
            if (_controllerManager is not null && GodotObject.IsInstanceValid(_controllerManager))
                _controllerManager.ControllerDetected += OnControllerDetected;
        }

        SyncHandSlots(instant: true);
        EnsureHandInitialized();

        if (!_isChooser)
        {
            if (_victimBlocker is not null && GodotObject.IsInstanceValid(_victimBlocker))
                _victimBlocker.GrabFocus();
        }
        else if (_controllerManager?.IsUsingDirectionalNavigation == true)
        {
            FocusFirstEligibleCard();
        }
    }

    private void OnControllerDetected()
    {
        if (_cleanedUp || !_isChooser || !IsInsideTree())
            return;

        if (_hoveredSlot is { Holder: { } activeHolder } && GodotObject.IsInstanceValid(activeHolder))
            activeHolder.GrabFocus();
        else
            FocusFirstEligibleCard();
    }

    private void FocusFirstEligibleCard()
    {
        if (DefaultFocusedControl is { } target && GodotObject.IsInstanceValid(target))
            target.GrabFocus();
    }

    private void OnResized()
    {
        if (_cleanedUp)
            return;
        UpdateCardLayoutTargets(instant: false);
    }

    private void OnTreeExiting()
    {
        UnsubscribeEvents();
        ClearFallbackHoverTips();
        ReleaseAllSlots();
        _selectionTcs.TrySetResult(null);
    }

    private void UnsubscribeEvents()
    {
        _allyHand.ContentsChanged -= OnAllyHandContentsChanged;
        if (_tree is not null)
        {
            _tree.ProcessFrame -= OnProcessFrame;
            _tree = null;
        }
        if (_controllerManager is not null)
        {
            if (GodotObject.IsInstanceValid(_controllerManager))
                _controllerManager.ControllerDetected -= OnControllerDetected;
            _controllerManager = null;
        }
    }

    private void OnRootGuiInput(InputEvent @event)
    {
        // Let directional navigation reach focused card holders in chooser mode; absorb stray clicks/cancel.
        if (!_isChooser)
        {
            if (@event is InputEventMouseButton or InputEventKey or InputEventJoypadButton)
                AcceptEvent();
            return;
        }

        if (@event is InputEventMouseButton)
            AcceptEvent();
    }

    private void OnVictimGuiInput(InputEvent @event)
    {
        // Block clicks, keys, and controller buttons while leaving mouse motion untouched so
        // PeerInputSynchronizer continues streaming the victim's live cursor position to Osty.
        if (@event is InputEventMouseButton or InputEventKey or InputEventJoypadButton or InputEventJoypadMotion)
        {
            AcceptEvent();
        }
    }

    private void OnAllyHandContentsChanged()
    {
        if (_cleanedUp || !IsInsideTree())
            return;

        SyncHandSlots(instant: false);
        CheckAbortAndTimeoutConditions(0f);
    }

    private void OnProcessFrame()
    {
        if (_cleanedUp || !IsInsideTree())
            return;

        float dt = (float)GetProcessDeltaTime();
        if (dt <= 0f || dt > 0.25f)
            dt = 1f / 60f;
        _time += dt;

        if (_pendingClearSlot is not null)
        {
            _hoverClearGraceRemaining -= dt;
            if (_hoverClearGraceRemaining <= 0f)
            {
                var toClear = _pendingClearSlot;
                _pendingClearSlot = null;
                if (ReferenceEquals(_hoveredSlot, toClear))
                    SetHoveredSlot(null, broadcastIfChooser: _isChooser);
            }
        }

        if (CheckAbortAndTimeoutConditions(dt))
            return;

        AnimateCardSlots(dt);
        AnimatePointingHand(dt);
    }

    private bool CheckAbortAndTimeoutConditions(float dt)
    {
        _elapsedSeconds += dt;

        if (_isChooser)
        {
            if (CombatManager.Instance.IsOverOrEnding ||
                !CombatManager.Instance.IsInProgress ||
                !_ally.Creature.IsAlive ||
                !_osty.Creature.IsAlive ||
                !_allyHand.Cards.Any(_filter))
            {
                _selectionTcs.TrySetResult(null);
                return true;
            }

            float remaining = OstyAllyHandPeekService.ChooserTimeoutSeconds - _elapsedSeconds;
            UpdateHeaderCountdown(remaining);
            if (remaining <= 0f)
            {
                _selectionTcs.TrySetResult(null);
                return true;
            }

            return false;
        }

        // Victim mode: auto-unlock UI if Osty goes silent past inactivity threshold or hits hard cap.
        _secondsSinceRemoteActivity += dt;
        float remainingInactivity = OstyAllyHandPeekService.VictimInactivityUnlockSeconds - _secondsSinceRemoteActivity;
        float remainingHard = OstyAllyHandPeekService.VictimHardUnlockSeconds - _elapsedSeconds;
        float victimRemaining = MathF.Min(remainingInactivity, remainingHard);
        UpdateHeaderCountdown(victimRemaining);

        if (!_victimTimeoutTriggered && victimRemaining <= 0f)
        {
            _victimTimeoutTriggered = true;
            _onVictimTimeoutUnlock?.Invoke();
            return true;
        }

        return false;
    }

    private void UpdateHeaderCountdown(float remainingSeconds)
    {
        if (!GodotObject.IsInstanceValid(_headerLabel))
            return;

        int displaySec = remainingSeconds <= CountdownDisplayThreshold
            ? Math.Max(1, (int)MathF.Ceiling(remainingSeconds))
            : -1;
        if (displaySec == _lastDisplayedCountdown)
            return;

        _lastDisplayedCountdown = displaySec;
        _headerLabel.Text = displaySec > 0 ? $"{_baseHeaderText} ({displaySec}s)" : _baseHeaderText;
    }

    private void SyncHandSlots(bool instant)
    {
        var liveCards = _allyHand.Cards;
        var existingByCard = new Dictionary<CardModel, PeekCardSlot>(_slots.Count, ReferenceEqualityComparer.Instance);
        foreach (var slot in _slots)
            existingByCard[slot.Card] = slot;

        var liveSet = new HashSet<CardModel>(liveCards, ReferenceEqualityComparer.Instance);
        foreach (var oldSlot in _slots)
        {
            if (liveSet.Contains(oldSlot.Card))
                continue;

            if (ReferenceEquals(_pendingClearSlot, oldSlot))
                _pendingClearSlot = null;
            if (ReferenceEquals(_hoveredSlot, oldSlot))
                SetHoveredSlot(null, broadcastIfChooser: _isChooser);

            DestroySlot(oldSlot);
        }

        _slots.Clear();
        foreach (var card in liveCards)
        {
            if (!existingByCard.TryGetValue(card, out var slot))
                slot = CreateSlot(card);

            bool eligible = _filter(card);
            slot.IsEligible = eligible;
            if (slot.CardNode is not null && GodotObject.IsInstanceValid(slot.CardNode))
            {
                slot.CardNode.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
                slot.CardNode.Modulate = eligible ? Colors.White : IneligibleModulate;
            }
            if (slot.Holder is not null && GodotObject.IsInstanceValid(slot.Holder))
            {
                slot.Holder.SetClickable(_isChooser && eligible);
                slot.Holder.FocusMode = _isChooser ? FocusModeEnum.All : FocusModeEnum.None;
            }
            if (slot.Hitbox is not null && GodotObject.IsInstanceValid(slot.Hitbox))
            {
                slot.Hitbox.MouseFilter = _isChooser ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
                slot.Hitbox.MouseDefaultCursorShape = (_isChooser && eligible)
                    ? CursorShape.PointingHand
                    : CursorShape.Arrow;
            }

            _slots.Add(slot);
        }

        if (_hoveredSlot is not null && (!_hoveredSlot.IsEligible || !_slots.Contains(_hoveredSlot)))
            SetHoveredSlot(null, broadcastIfChooser: _isChooser);

        // Victim-side out-of-order draw guard: if a hover packet arrived slightly before this card entered hand, lock on now.
        if (!_isChooser && _hasRemoteHoverTarget && _hoveredSlot is null)
        {
            var lateMatch = FindSlotByCombatCardIndex(_remoteHoverCardIndex);
            if (lateMatch is not null)
                SetHoveredSlot(lateMatch, broadcastIfChooser: false);
        }

        RefreshFocusNeighbors();
        UpdateCardLayoutTargets(instant);
    }

    private PeekCardSlot CreateSlot(CardModel card)
    {
        var root = new Control
        {
            Name = $"PeekCard_{card.Id.Entry}",
            MouseFilter = MouseFilterEnum.Ignore
        };
        _handContainer.AddChild(root);

        var cardNode = NCard.Create(card, ModelVisibility.Visible);
        NPreviewCardHolder? holder = null;
        Control? hitbox = null;
        Vector2 baseHitboxPos = -NCard.defaultSize * 0.5f;
        Vector2 baseHitboxSize = NCard.defaultSize;

        if (cardNode is not null)
        {
            holder = NPreviewCardHolder.Create(cardNode, showHoverTips: _isChooser, scaleOnHover: false);
            if (holder is not null)
            {
                holder.SetCardScale(Vector2.One);
                holder.FocusMode = _isChooser ? FocusModeEnum.All : FocusModeEnum.None;
                holder.SetClickable(_isChooser && _filter(card));
                root.AddChildSafely(holder);
                cardNode.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
                cardNode.MouseFilter = MouseFilterEnum.Ignore;

                hitbox = holder.Hitbox;
                if (hitbox is not null)
                {
                    hitbox.MouseFilter = _isChooser ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
                    baseHitboxPos = hitbox.Position;
                    baseHitboxSize = hitbox.Size.X > 1f && hitbox.Size.Y > 1f ? hitbox.Size : NCard.defaultSize;
                }
            }
            else
            {
                // Headless / TestMode fallback when NPreviewCardHolder.Create returns null.
                cardNode.MouseFilter = MouseFilterEnum.Ignore;
                root.AddChildSafely(cardNode);
                cardNode.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            }
        }

        if (holder is null && hitbox is null)
        {
            hitbox = new Control
            {
                Name = "Hitbox",
                Position = baseHitboxPos,
                Size = baseHitboxSize,
                MouseFilter = _isChooser ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore
            };
            root.AddChild(hitbox);
        }

        var slot = new PeekCardSlot
        {
            Card = card,
            Root = root,
            Holder = holder,
            CardNode = cardNode,
            Hitbox = hitbox,
            BaseHitboxPosition = baseHitboxPos,
            BaseHitboxSize = baseHitboxSize,
            IsEligible = _filter(card)
        };

        if (_isChooser)
        {
            if (holder is not null)
            {
                holder.FocusEntered += () => OnSlotHighlighted(slot, viaNativeHolder: true);
                holder.FocusExited += () => OnSlotUnhighlighted(slot, viaNativeHolder: true, fromMouseLeave: false);
                holder.Pressed += _ => OnSlotPressed(slot);
                if (holder.Hitbox is not null)
                    WireNativeHolderHitbox(slot);
                else
                    holder.Ready += () => WireNativeHolderHitbox(slot);
            }
            else if (hitbox is not null)
            {
                hitbox.MouseEntered += () => OnSlotHighlighted(slot, viaNativeHolder: false);
                hitbox.MouseExited += () => OnSlotUnhighlighted(slot, viaNativeHolder: false, fromMouseLeave: true);
                hitbox.GuiInput += e =>
                {
                    if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    {
                        AcceptEvent();
                        OnSlotPressed(slot);
                    }
                };
            }
        }

        return slot;
    }

    private void WireNativeHolderHitbox(PeekCardSlot slot)
    {
        if (_cleanedUp || slot.Holder is not { } holder || !GodotObject.IsInstanceValid(holder) || holder.Hitbox is not { } hb)
            return;

        slot.Hitbox = hb;
        slot.BaseHitboxPosition = hb.Position;
        slot.BaseHitboxSize = hb.Size.X > 1f && hb.Size.Y > 1f ? hb.Size : NCard.defaultSize;
        hb.MouseFilter = _isChooser ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        hb.MouseDefaultCursorShape = (_isChooser && slot.IsEligible)
            ? CursorShape.PointingHand
            : CursorShape.Arrow;
        hb.Focused += _ => OnSlotHighlighted(slot, viaNativeHolder: true);
        hb.Unfocused += _ => OnSlotUnhighlighted(slot, viaNativeHolder: true, fromMouseLeave: true);
    }

    private void RefreshFocusNeighbors()
    {
        if (!_isChooser || _slots.Count == 0)
            return;

        var holders = _slots
            .Select(s => s.Holder)
            .Where(h => h is not null && GodotObject.IsInstanceValid(h) && h.IsInsideTree())
            .Cast<NPreviewCardHolder>()
            .ToList();

        int count = holders.Count;
        if (count == 0)
            return;

        for (int i = 0; i < count; i++)
        {
            var current = holders[i];
            var left = holders[(i - 1 + count) % count];
            var right = holders[(i + 1) % count];
            var selfPath = current.GetPath();

            current.FocusNeighborLeft = left.GetPath();
            current.FocusNeighborRight = right.GetPath();
            current.FocusNeighborTop = selfPath;
            current.FocusNeighborBottom = selfPath;
        }
    }

    private void OnSlotHighlighted(PeekCardSlot slot, bool viaNativeHolder)
    {
        if (_cleanedUp || !_isChooser)
            return;

        if (!viaNativeHolder)
            ShowFallbackHoverTips(slot);

        // Cancel any pending leave-grace immediately when entering a card so rapid card-to-card sweeps never flicker.
        _pendingClearSlot = null;
        _hoverClearGraceRemaining = 0f;

        if (slot.IsEligible)
            SetHoveredSlot(slot, broadcastIfChooser: true);
        else
            SetHoveredSlot(null, broadcastIfChooser: true);
    }

    private void OnSlotUnhighlighted(PeekCardSlot slot, bool viaNativeHolder, bool fromMouseLeave)
    {
        if (_cleanedUp || !_isChooser)
            return;

        if (!viaNativeHolder && ReferenceEquals(_activeFallbackHoverTipOwner, slot.Hitbox))
            ClearFallbackHoverTips();

        // Keep highlight active if gamepad focus still rests on this holder when only the mouse moved away.
        if (fromMouseLeave && slot.Holder is { } h && GodotObject.IsInstanceValid(h) && h.HasFocus())
            return;

        if (!ReferenceEquals(_hoveredSlot, slot))
            return;

        // Short grace window prevents edge-of-card mouse jitter and avoids redundant unhover->rehover network packets.
        _pendingClearSlot = slot;
        _hoverClearGraceRemaining = HoverClearGraceSeconds;
    }

    private void OnSlotPressed(PeekCardSlot slot)
    {
        if (_cleanedUp || !_isChooser)
            return;

        if (!slot.IsEligible || !IsCardStillSelectable(slot.Card))
            return;

        ClearFallbackHoverTips();
        _selectionTcs.TrySetResult(slot.Card);
    }

    private bool IsCardStillSelectable(CardModel card) =>
        !CombatManager.Instance.IsOverOrEnding &&
        _ally.Creature.IsAlive &&
        card.Owner == _ally &&
        card.Pile?.Type == PileType.Hand &&
        _filter(card);

    private void SetHoveredSlot(PeekCardSlot? slot, bool broadcastIfChooser)
    {
        if (ReferenceEquals(_hoveredSlot, slot))
            return;

        var previous = _hoveredSlot;
        if (previous is not null && slot is null)
            _lingerRemaining = HandLingerDuration;
        else if (slot is not null)
            _lingerRemaining = 0f;

        _hoveredSlot = slot;
        UpdateSlotHitboxCushion(previous, isHovered: false);
        UpdateSlotHitboxCushion(slot, isHovered: true);
        UpdateCardLayoutTargets(instant: false);

        if (broadcastIfChooser)
            BroadcastCurrentHover();
    }

    /// <summary>
    /// Extends the hovered card's hitbox downward by HoverLiftY (+ padding) and slightly sideways so lifting the card
    /// never pulls the bottom edge out from under a stationary cursor (eliminating classic hand-edge hover jitter).
    /// </summary>
    private void UpdateSlotHitboxCushion(PeekCardSlot? slot, bool isHovered)
    {
        if (!_isChooser || slot?.Hitbox is null || !GodotObject.IsInstanceValid(slot.Hitbox))
            return;

        if (isHovered && slot.IsEligible)
        {
            slot.Hitbox.Position = new Vector2(
                slot.BaseHitboxPosition.X - HoverHitboxSidePad,
                slot.BaseHitboxPosition.Y);
            slot.Hitbox.Size = new Vector2(
                slot.BaseHitboxSize.X + HoverHitboxSidePad * 2f,
                slot.BaseHitboxSize.Y + HoverHitboxBottomPad);
        }
        else
        {
            slot.Hitbox.Position = slot.BaseHitboxPosition;
            slot.Hitbox.Size = slot.BaseHitboxSize;
        }
    }

    private void BroadcastCurrentHover()
    {
        if (_hoveredSlot is { IsEligible: true } slot && TryGetCombatCardIndex(slot.Card, out uint cardIndex))
        {
            if (_hasSentHover && _lastSentCardIndex == cardIndex)
                return;
            _hasSentHover = true;
            _lastSentCardIndex = cardIndex;
            OstyAllyHandPeekService.SendHoverUpdate(_choiceId, _osty.NetId, _ally.NetId, true, cardIndex);
            return;
        }

        if (!_hasSentHover)
            return;
        _hasSentHover = false;
        _lastSentCardIndex = 0u;
        OstyAllyHandPeekService.SendHoverUpdate(_choiceId, _osty.NetId, _ally.NetId, false, 0u);
    }

    private void UpdateCardLayoutTargets(bool instant)
    {
        int count = _slots.Count;
        if (count == 0)
            return;

        int hoveredIndex = _hoveredSlot is not null ? _slots.IndexOf(_hoveredSlot) : -1;
        Vector2 baseScale = GetSafeHandScale(count);

        for (int i = 0; i < count; i++)
        {
            var slot = _slots[i];
            Vector2 pos = GetSafeHandPosition(count, i);
            float angleDeg = GetSafeHandAngle(count, i);
            Vector2 scale = baseScale;
            int zIndex = i;

            if (hoveredIndex >= 0)
            {
                if (i == hoveredIndex)
                {
                    pos += new Vector2(0f, -HoverLiftY);
                    angleDeg = 0f;
                    scale = Vector2.One * HoverScale;
                    zIndex = count + 4;
                }
                else
                {
                    // Gentle horizontal spread away from the hovered card to reduce overlap without jarring neighbors.
                    int dist = Math.Abs(i - hoveredIndex);
                    float push = dist == 1 ? 40f : dist == 2 ? 16f : 6f;
                    pos += new Vector2(Math.Sign(i - hoveredIndex) * push, 0f);
                }
            }

            slot.TargetPosition = pos;
            slot.TargetScale = scale;
            slot.TargetRotationDeg = angleDeg;

            if (GodotObject.IsInstanceValid(slot.Root))
            {
                slot.Root.ZIndex = zIndex;
                if (instant)
                {
                    slot.Root.Position = pos;
                    slot.Root.Scale = scale;
                    slot.Root.RotationDegrees = angleDeg;
                }
            }

            if (slot.CardNode is not null && GodotObject.IsInstanceValid(slot.CardNode))
            {
                slot.CardNode.Modulate = !slot.IsEligible
                    ? IneligibleModulate
                    : i == hoveredIndex ? EligibleHoverTint : Colors.White;
            }
        }
    }

    private void AnimateCardSlots(float dt)
    {
        float t = 1f - Mathf.Exp(-CardLerpSpeed * dt);
        foreach (var slot in _slots)
        {
            if (!GodotObject.IsInstanceValid(slot.Root))
                continue;
            slot.Root.Position = slot.Root.Position.Lerp(slot.TargetPosition, t);
            slot.Root.Scale = slot.Root.Scale.Lerp(slot.TargetScale, t);
            slot.Root.RotationDegrees = Mathf.Lerp(slot.Root.RotationDegrees, slot.TargetRotationDeg, t);
        }
    }

    private Vector2 GetScreenSize()
    {
        if (Size.X > 1f && Size.Y > 1f)
            return Size;
        Vector2 vp = GetViewportRect().Size;
        return (vp.X > 1f && vp.Y > 1f) ? vp : new Vector2(1920f, 1080f);
    }

    private void EnsureHandInitialized()
    {
        if (_handInitialized || !GodotObject.IsInstanceValid(_handPivot))
            return;

        Vector2 screenSize = GetScreenSize();
        Vector2 restPos = new(screenSize.X * 0.5f, HandRetractY);
        _handPivot.Position = restPos;
        _handPivot.Rotation = Mathf.Pi;
        _lastPointTarget = restPos;
        _lastPointRotation = Mathf.Pi;
        _handInitialized = true;
    }

    private void AnimatePointingHand(float dt)
    {
        EnsureHandInitialized();
        if (!GodotObject.IsInstanceValid(_handPivot))
            return;

        Vector2 screenSize = GetScreenSize();
        Vector2 targetPos;
        float targetRot;
        float speed;

        if (_hoveredSlot is { IsEligible: true } slot && GodotObject.IsInstanceValid(slot.Root))
        {
            Vector2 cardCenter = _handContainer.Position + slot.TargetPosition;
            float halfCardHeight = NCard.defaultSize.Y * 0.5f * HoverScale;
            Vector2 fingertipAnchor = cardCenter + new Vector2(0f, -halfCardHeight - 18f);

            Vector2 organicOffset = new(
                Mathf.Sin(_time * 2.1f) * 4.5f,
                Mathf.Sin(_time * 3.3f) * 6.5f);

            targetPos = fingertipAnchor + organicOffset;
            float normX = Mathf.Clamp((cardCenter.X - screenSize.X * 0.5f) / MathF.Max(1f, screenSize.X * 0.45f), -1f, 1f);
            targetRot = Mathf.Pi - normX * 0.22f + Mathf.Sin(_time * 1.8f) * 0.018f;
            _lastPointTarget = fingertipAnchor;
            _lastPointRotation = targetRot;
            speed = HandExtendSpeed;
        }
        else if (_lingerRemaining > 0f)
        {
            _lingerRemaining = MathF.Max(0f, _lingerRemaining - dt);
            targetPos = _lastPointTarget;
            targetRot = _lastPointRotation;
            speed = HandExtendSpeed * 0.5f;
        }
        else
        {
            float retractX = _lastPointTarget.X > 1f ? _lastPointTarget.X : screenSize.X * 0.5f;
            targetPos = new Vector2(retractX, HandRetractY);
            targetRot = Mathf.Pi;
            speed = HandRetractSpeed;
        }

        float t = 1f - Mathf.Exp(-speed * dt);
        _handPivot.Position = _handPivot.Position.Lerp(targetPos, t);
        _handPivot.Rotation = Mathf.LerpAngle(_handPivot.Rotation, targetRot, t);
    }

    private PeekCardSlot? FindSlotByCombatCardIndex(uint combatCardIndex)
    {
        foreach (var slot in _slots)
        {
            if (TryGetCombatCardIndex(slot.Card, out uint idx) && idx == combatCardIndex)
                return slot;
        }
        return null;
    }

    private void ShowFallbackHoverTips(PeekCardSlot slot)
    {
        ClearFallbackHoverTips();
        if (slot.Hitbox is null || !GodotObject.IsInstanceValid(slot.Hitbox))
            return;

        try
        {
            var tips = slot.Card.HoverTips.ToList();
            if (tips.Count == 0)
                return;

            float centerX = GetScreenSize().X * 0.5f;
            var alignment = slot.Root.GlobalPosition.X > centerX
                ? HoverTipAlignment.Left
                : HoverTipAlignment.Right;
            NHoverTipSet.CreateAndShow(slot.Hitbox, tips, alignment);
            _activeFallbackHoverTipOwner = slot.Hitbox;
        }
        catch
        {
            // Hover tips are purely visual; ignore if unavailable.
        }
    }

    private void ClearFallbackHoverTips()
    {
        if (_activeFallbackHoverTipOwner is not null)
        {
            if (GodotObject.IsInstanceValid(_activeFallbackHoverTipOwner))
                NHoverTipSet.Remove(_activeFallbackHoverTipOwner);
            _activeFallbackHoverTipOwner = null;
        }
    }

    private void ReleaseAllSlots()
    {
        foreach (var slot in _slots)
            DestroySlot(slot);
        _slots.Clear();
        _hoveredSlot = null;
        _pendingClearSlot = null;
    }

    private static void DestroySlot(PeekCardSlot slot)
    {
        if (slot.Holder is not null && GodotObject.IsInstanceValid(slot.Holder))
        {
            NHoverTipSet.Remove(slot.Holder);
            slot.Holder.QueueFreeSafely();
        }
        else
        {
            if (slot.Hitbox is not null && GodotObject.IsInstanceValid(slot.Hitbox))
                NHoverTipSet.Remove(slot.Hitbox);

            if (slot.CardNode is not null && GodotObject.IsInstanceValid(slot.CardNode))
                slot.CardNode.QueueFreeSafely();
        }

        if (GodotObject.IsInstanceValid(slot.Root))
            slot.Root.QueueFreeSafely();
    }

    private static bool TryGetCombatCardIndex(CardModel card, out uint index)
    {
        try
        {
            index = NetCombatCard.FromModel(card).CombatCardIndex;
            return true;
        }
        catch
        {
            index = 0u;
            return false;
        }
    }

    private static Vector2 GetSafeHandPosition(int count, int index)
    {
        if (count <= 10)
            return HandPosHelper.GetPosition(count, index);

        float t = count <= 1 ? 0.5f : (float)index / (count - 1);
        float x = Mathf.Lerp(-640f, 640f, t);
        float arch = 4f * (t - 0.5f) * (t - 0.5f);
        float y = Mathf.Lerp(-50f, 44f, arch);
        return new Vector2(x, y);
    }

    private static float GetSafeHandAngle(int count, int index)
    {
        if (count <= 10)
            return HandPosHelper.GetAngle(count, index);

        float t = count <= 1 ? 0.5f : (float)index / (count - 1);
        return Mathf.Lerp(-16f, 16f, t);
    }

    private static Vector2 GetSafeHandScale(int count) =>
        count <= 10 ? HandPosHelper.GetScale(count) : Vector2.One * 0.60f;
}
