using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Osty.Cards;
using Osty.Mechanics;

namespace Osty.Visuals;

internal sealed class CardDebtChainVisualHelper
{
    private const string WarningName = "OstyDebtWarningOverlay";
    private const string ChainName = "OstyQueenChainOverlay";
    private const string ChainReleasingName = "OstyQueenChainReleasing";
    private const string QueenBoundScenePath = "res://scenes/cards/overlays/afflictions/bound.tscn";

    private static readonly Color Crimson = new("E04F5F");

    private readonly HashSet<Control> _lastWarnings = [];
    private readonly HashSet<Control> _currentWarnings = [];
    private readonly Dictionary<Control, CardModel> _activeChains = [];
    private readonly HashSet<Control> _currentChains = [];
    private readonly HashSet<Control> _releasingChains = [];
    private PackedScene? _boundScene;

    public void Refresh(Player? player, float time, bool hideTemporarily = false)
    {
        var hand = NPlayerHand.Instance;
        var state = player is null ? null : BoneDebtService.ExistingState(player.Creature);
        if (player is not null && hand is not null)
        {
            float pulse = 0.52f + 0.34f * (0.5f + 0.5f * Mathf.Sin(time * 4.6f));
            foreach (var holder in hand.ActiveHolders)
            {
                if (holder.CardNode is not { Model: OstyBoneDebt debt } node)
                    continue;

                var container = node.GetNode<Control>("CardContainer");
                bool chained = BoneDebtService.IsChained(debt);

                // 1. Dark-red pulsing warning border on every Bone Debt in hand.
                if (!hideTemporarily)
                {
                    var warning = container.GetNodeOrNull<Control>(WarningName) ?? CreateWarning(container);
                    warning.Show();
                    warning.Modulate = new Color(1, 1, 1, chained ? 0.35f : pulse);
                    _currentWarnings.Add(warning);
                }

                // 2. Official Queen Boss chain overlay when sealed by Defer Payment.
                Node host = node.OverlayContainer ?? container;
                var chain = host.GetNodeOrNull<Control>(ChainName);
                if (chained)
                {
                    if (chain is null)
                    {
                        chain = CreateQueenChain(host);
                        if (chain is not null && !hideTemporarily)
                            AnimateChainLock(chain);
                    }
                    if (chain is not null)
                    {
                        chain.Visible = !hideTemporarily;
                        _activeChains[chain] = debt;
                        _currentChains.Add(chain);
                    }
                }
                else if (chain is not null)
                {
                    bool animateUnlock = !hideTemporarily && state?.RecentlyUnchained.Remove(debt) == true;
                    _activeChains.Remove(chain);
                    ReleaseChainNode(chain, animateUnlock);
                }
            }
        }

        foreach (var warning in _lastWarnings)
        {
            if (!_currentWarnings.Contains(warning) && GodotObject.IsInstanceValid(warning))
                warning.Hide();
        }
        _lastWarnings.Clear();
        _lastWarnings.UnionWith(_currentWarnings);
        _currentWarnings.Clear();

        var staleChains = new List<Control>();
        foreach (var (chain, card) in _activeChains)
        {
            if (!_currentChains.Contains(chain))
            {
                staleChains.Add(chain);
                if (GodotObject.IsInstanceValid(chain))
                {
                    bool animateUnlock = state?.RecentlyUnchained.Remove(card) == true;
                    ReleaseChainNode(chain, animateUnlock);
                }
            }
        }
        foreach (var chain in staleChains)
            _activeChains.Remove(chain);
        _currentChains.Clear();
    }

    public void Detach()
    {
        foreach (var warning in _lastWarnings)
        {
            if (GodotObject.IsInstanceValid(warning))
                warning.Hide();
        }
        _lastWarnings.Clear();
        foreach (var chain in _activeChains.Keys)
        {
            if (GodotObject.IsInstanceValid(chain))
                chain.QueueFree();
        }
        _activeChains.Clear();
        foreach (var releasing in _releasingChains)
        {
            if (GodotObject.IsInstanceValid(releasing))
                releasing.QueueFree();
        }
        _releasingChains.Clear();
    }

    internal static void HideOnCard(NCard card)
    {
        if (card.GetNodeOrNull<Control>("CardContainer") is { } container)
            container.GetNodeOrNull<Control>(WarningName)?.Hide();
        Node? host = card.OverlayContainer ?? card.GetNodeOrNull<Control>("CardContainer");
        if (host is null)
            return;
        foreach (var child in host.GetChildren())
        {
            if (child is Control c && GodotObject.IsInstanceValid(c) &&
                (c.Name == ChainName || c.Name == ChainReleasingName))
            {
                c.QueueFree();
            }
        }
    }

    private static Control CreateWarning(Control container)
    {
        var overlay = new Control { Name = WarningName, MouseFilter = Control.MouseFilterEnum.Ignore };
        var edge = new Panel
        {
            Name = "DebtEdge",
            Position = NCard.defaultSize * -0.5f + new Vector2(2, 2),
            Size = NCard.defaultSize - new Vector2(4, 4),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var box = new StyleBoxFlat
        {
            DrawCenter = false,
            BorderColor = Crimson with { A = 0.85f },
            BorderWidthLeft = 4,
            BorderWidthRight = 4,
            BorderWidthTop = 4,
            BorderWidthBottom = 4,
            CornerRadiusTopLeft = 21,
            CornerRadiusTopRight = 21,
            CornerRadiusBottomLeft = 21,
            CornerRadiusBottomRight = 21,
            ShadowColor = Crimson with { A = 0.52f },
            ShadowSize = 11
        };
        edge.AddThemeStyleboxOverride("panel", box);
        overlay.AddChild(edge);
        container.AddChild(overlay);
        return overlay;
    }

    private Control? CreateQueenChain(Node host)
    {
        _boundScene ??= ResourceLoader.Exists(QueenBoundScenePath)
            ? GD.Load<PackedScene>(QueenBoundScenePath)
            : null;
        if (_boundScene?.Instantiate() is not Control instance)
            return null;
        instance.Name = ChainName;
        instance.MouseFilter = Control.MouseFilterEnum.Ignore;
        host.AddChild(instance);
        return instance;
    }

    private static void AnimateChainLock(Control chain)
    {
        chain.Scale = Vector2.One * 1.16f;
        chain.Modulate = new Color(1.2f, 1.0f, 1.25f, 0.0f);
        var tween = chain.CreateTween().SetParallel(true);
        tween.TweenProperty(chain, "scale", Vector2.One, 0.18)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(chain, "modulate", Colors.White, 0.16);
    }

    private void ReleaseChainNode(Control chain, bool animateUnlock)
    {
        if (!animateUnlock)
        {
            chain.QueueFree();
            return;
        }
        chain.Name = ChainReleasingName;
        _releasingChains.Add(chain);
        var tween = chain.CreateTween().SetParallel(true);
        tween.TweenProperty(chain, "scale", Vector2.One * 1.24f, 0.26)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(chain, "modulate", new Color(1.5f, 1.35f, 1.6f, 0.0f), 0.26);
        tween.Chain().TweenCallback(Callable.From(() =>
        {
            _releasingChains.Remove(chain);
            if (GodotObject.IsInstanceValid(chain))
                chain.QueueFree();
        }));
    }
}
