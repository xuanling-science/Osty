using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;
using Osty.Visuals;

namespace Osty.Mechanics;

/// <summary>
/// Ephemeral multiplayer packet broadcast whenever Osty hovers or unhovers a card
/// inside the live ally-hand peek modal for "这是啥？扔了" (OstyBorrowedWallPunch).
/// Includes a strict protocol version tag alongside STS2's native ModManager
/// gameplay-affecting mod version handshake (id + version).
/// </summary>
public sealed class OstyAllyPeekHoverMessage : ICustomMessage
{
    public const ushort CurrentProtocolVersion = 1;

    private static bool _loggedProtocolMismatch;

    public ushort ProtocolVersion = CurrentProtocolVersion;
    public uint ChoiceId;
    public ulong ChooserNetId;
    public ulong AllyNetId;
    public bool HasHover;
    public uint HoveredCombatCardIndex;

    public bool ShouldBroadcast => true;
    public bool ShouldBuffer => false;
    public NetTransferMode Mode => NetTransferMode.Reliable;
    public LogLevel LogLevel => LogLevel.VeryDebug;

    public void Serialize(PacketWriter writer)
    {
        writer.WriteUInt(ProtocolVersion, 16);
        writer.WriteUInt(ChoiceId);
        writer.WriteULong(ChooserNetId);
        writer.WriteULong(AllyNetId);
        writer.WriteBool(HasHover);
        if (HasHover)
            writer.WriteUInt(HoveredCombatCardIndex);
    }

    public void Deserialize(PacketReader reader)
    {
        ProtocolVersion = (ushort)reader.ReadUInt(16);
        if (ProtocolVersion != CurrentProtocolVersion)
        {
            HasHover = false;
            HoveredCombatCardIndex = 0u;
            return;
        }

        ChoiceId = reader.ReadUInt();
        ChooserNetId = reader.ReadULong();
        AllyNetId = reader.ReadULong();
        HasHover = reader.ReadBool();
        HoveredCombatCardIndex = HasHover ? reader.ReadUInt() : 0u;
    }

    public void HandleMessage(ulong senderId)
    {
        if (ProtocolVersion != CurrentProtocolVersion)
        {
            if (!_loggedProtocolMismatch)
            {
                _loggedProtocolMismatch = true;
                GD.PushWarning(
                    $"[Osty] Ignoring OstyAllyPeekHoverMessage with mismatched protocol version {ProtocolVersion} (expected {CurrentProtocolVersion}). Ensure all players run the same Osty mod version.");
            }
            return;
        }

        // Chooser drives their own pointing hand locally; ignore any host broadcast echo.
        if (LocalContext.NetId == ChooserNetId)
            return;

        OstyAllyHandPeekService.OnRemoteHoverReceived(
            ChoiceId, ChooserNetId, AllyNetId, HasHover, HoveredCombatCardIndex);
    }
}

/// <summary>
/// Coordinates synchronized ally-hand peeking for OstyBorrowedWallPunch:
/// - Osty views the chosen ally's live hand (mouse + official STS2 gamepad navigation) and picks 1 card to Toss.
/// - The chosen ally sees a locked live mirror showing Osty's pointing hand in real time.
/// - Deterministic final card choice syncs via PlayerChoiceSynchronizer (NetCombatCard).
/// - Safety timeout thresholds prevent permanent lockouts on high latency or AFK without ever desyncing combat state.
/// </summary>
internal static class OstyAllyHandPeekService
{
    /// <summary>
    /// If Osty does not pick within this duration, chooser modal auto-closes and syncs an empty choice cleanly.
    /// </summary>
    internal const float ChooserTimeoutSeconds = 60f;

    /// <summary>
    /// If the victim receives no hover activity from Osty for this duration (e.g. packet stall / AFK),
    /// the victim's locked modal automatically closes to restore UI control while combat sync stays deterministic.
    /// </summary>
    internal const float VictimInactivityUnlockSeconds = 30f;

    /// <summary>
    /// Hard upper bound on how long the victim's modal can stay locked even if hover packets keep arriving.
    /// </summary>
    internal const float VictimHardUnlockSeconds = 60f;

    private readonly record struct PeekSessionKey(uint ChoiceId, ulong ChooserNetId, ulong AllyNetId);
    private readonly record struct HoverSnapshot(bool HasHover, uint CombatCardIndex);

    private static readonly Dictionary<PeekSessionKey, OstyAllyHandPeekScreen> ActiveVictimScreens = new();
    private static readonly Dictionary<PeekSessionKey, HoverSnapshot> PendingHoverSnapshots = new();
    private static int? _savedRemoteCursorZIndex;
    private static bool? _savedRemoteCursorZAsRelative;

    /// <summary>
    /// While Osty is peeking a chosen ally's hand, holds the ally's NetId so their live remote mouse cursor
    /// is kept visible and layered above our modal (allowing the ally to point at cards they want tossed).
    /// </summary>
    internal static ulong? ActivePeekCursorPartnerNetId { get; private set; }

    public static async Task<CardModel?> SelectAllyCardToTossAsync(
        PlayerChoiceContext context,
        Player osty,
        Player ally,
        Func<CardModel, bool> filter)
    {
        if (ally.PlayerCombatState is null || !ally.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return null;

        var allyHand = PileType.Hand.GetPile(ally);
        var initialEligible = allyHand.Cards.Where(filter).ToList();
        if (initialEligible.Count == 0)
            return null;

        // Support automated / headless card selectors (e.g., CardSelectorStack.SetTestSelector in regression tests).
        var selector = RunManager.Instance.CardSelectorStack.GetSelector(osty)
            ?? (LocalContext.IsMe(osty) ? RunManager.Instance.CardSelectorStack.LocalSelector : null);
        if (selector is not null)
        {
            var picked = await selector.GetSelectedCards(initialEligible, 1, 1);
            return picked.FirstOrDefault(c => IsStillValidTarget(c, ally, filter));
        }

        uint choiceId = RunManager.Instance.PlayerChoiceSynchronizer.ReserveChoiceId(osty);
        await context.SignalPlayerChoiceBegun(osty, PlayerChoiceOptions.CancelPlayCardActions);

        try
        {
            if (LocalContext.IsMe(osty))
                return await RunChooserFlowAsync(choiceId, osty, ally, filter, initialEligible);

            if (LocalContext.IsMe(ally))
                return await RunVictimFlowAsync(choiceId, osty, ally, filter);

            // 3rd/4th peers neither choose nor get locked; wait for deterministic choice sync.
            var remoteResult = await RunManager.Instance.PlayerChoiceSynchronizer.WaitForRemoteChoice(osty, choiceId);
            return ValidateChosenCard(remoteResult.AsCombatCards().FirstOrDefault(), ally, filter);
        }
        finally
        {
            await context.SignalPlayerChoiceEnded();
        }
    }

    private static async Task<CardModel?> RunChooserFlowAsync(
        uint choiceId,
        Player osty,
        Player ally,
        Func<CardModel, bool> filter,
        List<CardModel> initialEligible)
    {
        CancelLocalHandInteractions();

        CardModel? chosen;
        var overlays = NOverlayStack.Instance;
        if (overlays is null)
        {
            chosen = initialEligible.FirstOrDefault(c => IsStillValidTarget(c, ally, filter));
        }
        else
        {
            var screen = new OstyAllyHandPeekScreen(choiceId, osty, ally, filter, isChooser: true);
            BeginRemoteCursorOverlay(ally.NetId);
            overlays.Push(screen);
            RefreshRemoteCursorVisibility();
            try
            {
                chosen = await screen.WaitForSelectionAsync();
            }
            finally
            {
                SendHoverUpdate(choiceId, osty.NetId, ally.NetId, hasHover: false, hoveredCombatCardIndex: 0u);
                CloseOverlaySafely(screen);
                EndRemoteCursorOverlay();
            }
        }

        chosen = ValidateChosenCard(chosen, ally, filter);
        var result = PlayerChoiceResult.FromMutableCombatCards(chosen is not null ? [chosen] : []);
        RunManager.Instance.PlayerChoiceSynchronizer.SyncLocalChoice(osty, choiceId, result);
        return chosen;
    }

    private static async Task<CardModel?> RunVictimFlowAsync(
        uint choiceId,
        Player osty,
        Player ally,
        Func<CardModel, bool> filter)
    {
        CancelLocalHandInteractions();

        var key = new PeekSessionKey(choiceId, osty.NetId, ally.NetId);
        OstyAllyHandPeekScreen? screen = null;
        var overlays = NOverlayStack.Instance;
        if (overlays is not null)
        {
            screen = new OstyAllyHandPeekScreen(
                choiceId,
                osty,
                ally,
                filter,
                isChooser: false,
                onVictimTimeoutUnlock: () => UnlockVictimOverlayOnTimeout(key, screen));
            ActiveVictimScreens[key] = screen;
            overlays.Push(screen);

            if (PendingHoverSnapshots.Remove(key, out var earlyHover))
                screen.ApplyRemoteHover(earlyHover.HasHover, earlyHover.CombatCardIndex);
        }

        try
        {
            var remoteResult = await RunManager.Instance.PlayerChoiceSynchronizer.WaitForRemoteChoice(osty, choiceId);
            return ValidateChosenCard(remoteResult.AsCombatCards().FirstOrDefault(), ally, filter);
        }
        finally
        {
            UnregisterVictimScreen(key, screen);
            if (screen is not null)
                CloseOverlaySafely(screen);
        }
    }

    private static void UnlockVictimOverlayOnTimeout(PeekSessionKey key, OstyAllyHandPeekScreen? screen)
    {
        if (screen is null)
            return;

        GD.PushWarning(
            $"[Osty] Ally peek overlay timed out on victim client (choiceId={key.ChoiceId}); unlocking UI while keeping choice sync intact.");
        UnregisterVictimScreen(key, screen);
        CloseOverlaySafely(screen);
    }

    private static void UnregisterVictimScreen(PeekSessionKey key, OstyAllyHandPeekScreen? screen)
    {
        if (ActiveVictimScreens.TryGetValue(key, out var active) && (screen is null || ReferenceEquals(active, screen)))
            ActiveVictimScreens.Remove(key);
        PendingHoverSnapshots.Remove(key);
    }

    internal static void SendHoverUpdate(
        uint choiceId,
        ulong chooserNetId,
        ulong allyNetId,
        bool hasHover,
        uint hoveredCombatCardIndex)
    {
        var runManager = RunManager.Instance;
        if (runManager is null || runManager.IsSingleplayerOrFakeMultiplayer)
            return;

        var netService = runManager.NetService;
        if (netService is not { IsConnected: true })
            return;

        try
        {
            CustomMessageWrapper.Send(new OstyAllyPeekHoverMessage
            {
                ProtocolVersion = OstyAllyPeekHoverMessage.CurrentProtocolVersion,
                ChoiceId = choiceId,
                ChooserNetId = chooserNetId,
                AllyNetId = allyNetId,
                HasHover = hasHover,
                HoveredCombatCardIndex = hoveredCombatCardIndex
            }, netService);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Osty] Failed to send ally peek hover update: {ex.Message}");
        }
    }

    internal static void OnRemoteHoverReceived(
        uint choiceId,
        ulong chooserNetId,
        ulong allyNetId,
        bool hasHover,
        uint hoveredCombatCardIndex)
    {
        if (LocalContext.NetId != allyNetId)
            return;

        var key = new PeekSessionKey(choiceId, chooserNetId, allyNetId);
        if (ActiveVictimScreens.TryGetValue(key, out var screen))
        {
            if (GodotObject.IsInstanceValid(screen) && screen.IsInsideTree())
                screen.ApplyRemoteHover(hasHover, hoveredCombatCardIndex);
            else
                ActiveVictimScreens.Remove(key);
            return;
        }

        // Handle rare packet race where hover arrives slightly before victim opens its modal.
        if (PendingHoverSnapshots.Count >= 16)
            PendingHoverSnapshots.Clear();
        PendingHoverSnapshots[key] = new HoverSnapshot(hasHover, hoveredCombatCardIndex);
    }

    internal static void ClearTransientState()
    {
        ActiveVictimScreens.Clear();
        PendingHoverSnapshots.Clear();
        EndRemoteCursorOverlay();
    }

    private static void BeginRemoteCursorOverlay(ulong partnerNetId)
    {
        ActivePeekCursorPartnerNetId = partnerNetId;
        try
        {
            var container = NGame.Instance?.RemoteCursorContainer;
            if (container is not null && GodotObject.IsInstanceValid(container))
            {
                _savedRemoteCursorZIndex ??= container.ZIndex;
                _savedRemoteCursorZAsRelative ??= container.ZAsRelative;
                container.ZAsRelative = false;
                container.ZIndex = 100;
            }
        }
        catch
        {
            // Ignore in headless or non-UI contexts.
        }
    }

    private static void EndRemoteCursorOverlay()
    {
        ActivePeekCursorPartnerNetId = null;
        try
        {
            var container = NGame.Instance?.RemoteCursorContainer;
            if (container is not null && GodotObject.IsInstanceValid(container))
            {
                if (_savedRemoteCursorZIndex.HasValue)
                {
                    container.ZIndex = _savedRemoteCursorZIndex.Value;
                    _savedRemoteCursorZIndex = null;
                }
                if (_savedRemoteCursorZAsRelative.HasValue)
                {
                    container.ZAsRelative = _savedRemoteCursorZAsRelative.Value;
                    _savedRemoteCursorZAsRelative = null;
                }
                RefreshRemoteCursorVisibility();
            }
            else
            {
                _savedRemoteCursorZIndex = null;
                _savedRemoteCursorZAsRelative = null;
            }
        }
        catch
        {
            _savedRemoteCursorZIndex = null;
        }
    }

    private static void RefreshRemoteCursorVisibility()
    {
        try
        {
            var container = NGame.Instance?.RemoteCursorContainer;
            if (container is not null && GodotObject.IsInstanceValid(container))
                container.ForceUpdateAllCursors();
        }
        catch
        {
            // Ignore in headless contexts.
        }
    }

    private static bool IsStillValidTarget(CardModel? card, Player ally, Func<CardModel, bool> filter) =>
        card is not null &&
        ally.Creature.IsAlive &&
        !CombatManager.Instance.IsOverOrEnding &&
        card.Owner == ally &&
        card.Pile?.Type == PileType.Hand &&
        filter(card);

    private static CardModel? ValidateChosenCard(CardModel? card, Player ally, Func<CardModel, bool> filter) =>
        IsStillValidTarget(card, ally, filter) ? card : null;

    private static void CancelLocalHandInteractions()
    {
        try
        {
            NCombatRoom.Instance?.Ui.Hand.CancelAllCardPlay();
            NHoverTipSet.Clear();
        }
        catch
        {
            // Ignore in headless or non-combat contexts.
        }
    }

    internal static void CloseOverlaySafely(OstyAllyHandPeekScreen screen)
    {
        if (!GodotObject.IsInstanceValid(screen))
            return;

        var overlays = NOverlayStack.Instance;
        if (overlays is not null && screen.IsInsideTree())
        {
            try
            {
                overlays.Remove(screen);
                return;
            }
            catch
            {
                // Fall back to direct cleanup if already removed from overlay stack.
            }
        }

        screen.CleanupAndFree();
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterCombatEnd))]
internal static class OstyAllyHandPeekCombatCleanupPatch
{
    private static void Postfix() => OstyAllyHandPeekService.ClearTransientState();
}

[HarmonyPatch(typeof(NRemoteMouseCursorContainer), "UpdateCursorVisibility")]
internal static class OstyAllyPeekRemoteCursorVisibilityPatch
{
    private static readonly System.Reflection.MethodInfo? GetCursorMethod =
        AccessTools.Method(typeof(NRemoteMouseCursorContainer), "GetCursor", [typeof(ulong)]);

    private static void Postfix(NRemoteMouseCursorContainer __instance)
    {
        if (OstyAllyHandPeekService.ActivePeekCursorPartnerNetId is not { } partnerNetId)
            return;

        if (GetCursorMethod?.Invoke(__instance, [partnerNetId]) is NRemoteMouseCursor cursor &&
            GodotObject.IsInstanceValid(cursor))
        {
            cursor.Visible = true;
        }
    }
}
