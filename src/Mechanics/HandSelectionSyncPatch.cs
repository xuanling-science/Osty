using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace Osty.Mechanics;

/// <summary>
/// Fixes a multiplayer hand-selection edge case where a player has already clicked a card in
/// CardSelectCmd.FromHand (awaiting Confirm) and a teammate's "这是啥？扔了" (OstyBorrowedWallPunch)
/// removes that card from hand before Confirm is pressed.
/// Without this patch, the stale card stays in NPlayerHand._selectedCards / _selectedHandCardContainer,
/// blocking the player from picking another card and causing the card play to whiff on Confirm.
/// </summary>
internal static class HandSelectionEvictionHelper
{
    private static readonly FieldInfo? SelectedCardsField =
        AccessTools.Field(typeof(NPlayerHand), "_selectedCards");
    private static readonly FieldInfo? SelectedContainerField =
        AccessTools.Field(typeof(NPlayerHand), "_selectedHandCardContainer");
    private static readonly FieldInfo? UpgradePreviewField =
        AccessTools.Field(typeof(NPlayerHand), "_upgradePreview");
    private static readonly FieldInfo? UpgradePreviewContainerField =
        AccessTools.Field(typeof(NPlayerHand), "_upgradePreviewContainer");
    private static readonly FieldInfo? SelectionFilterField =
        AccessTools.Field(typeof(NPlayerHand), "_currentSelectionFilter");
    private static readonly FieldInfo? SelectionTcsField =
        AccessTools.Field(typeof(NPlayerHand), "_selectionCompletionSource");

    private static readonly MethodInfo? UpdateVisibilityMethod =
        AccessTools.Method(typeof(NPlayerHand), "UpdateSelectModeCardVisibility");
    private static readonly MethodInfo? RefreshConfirmMethod =
        AccessTools.Method(typeof(NPlayerHand), "RefreshSelectModeConfirmButton");
    private static readonly MethodInfo? RefreshLayoutMethod =
        AccessTools.Method(typeof(NPlayerHand), "RefreshLayout");
    private static readonly MethodInfo? RefreshSelectedPositionsMethod =
        AccessTools.Method(typeof(NSelectedHandCardContainer), "RefreshHolderPositions");
    private static readonly PropertyInfo? HoldersProp =
        AccessTools.Property(typeof(NPlayerHand), "Holders");

    internal static bool TryEvictRemovedCardFromSelection(NPlayerHand hand, CardModel removedCard)
    {
        if (!hand.IsInCardSelection)
            return false;

        bool removedAny = false;

        if (SelectedCardsField?.GetValue(hand) is List<CardModel> selectedCards &&
            selectedCards.Remove(removedCard))
        {
            removedAny = true;
        }

        if (SelectedContainerField?.GetValue(hand) is NSelectedHandCardContainer container &&
            GodotObject.IsInstanceValid(container))
        {
            var staleHolders = container.Holders
                .Where(h => GodotObject.IsInstanceValid(h) && ReferenceEquals(h.CardModel, removedCard))
                .ToArray();
            if (staleHolders.Length > 0)
            {
                removedAny = true;
                foreach (var holder in staleHolders)
                    RemoveSelectedHolderWithoutReturningToHand(container, holder);
                RefreshSelectedPositionsMethod?.Invoke(container, null);
            }
        }

        if (UpgradePreviewField?.GetValue(hand) is { } previewObj)
        {
            var cardProp = previewObj.GetType().GetProperty("Card");
            if (cardProp is not null && ReferenceEquals(cardProp.GetValue(previewObj), removedCard))
            {
                removedAny = true;
                cardProp.SetValue(previewObj, null);
                if (UpgradePreviewContainerField?.GetValue(hand) is CanvasItem previewContainer &&
                    GodotObject.IsInstanceValid(previewContainer))
                {
                    previewContainer.Visible = false;
                }
            }
        }

        if (!removedAny)
            return false;

        RefreshHandSelectionState(hand);
        return true;
    }

    internal static void EvictAllCardsNoLongerInHand(NPlayerHand hand)
    {
        if (!hand.IsInCardSelection)
            return;

        bool removedAny = false;

        if (SelectedCardsField?.GetValue(hand) is List<CardModel> selectedCards)
        {
            for (int i = selectedCards.Count - 1; i >= 0; i--)
            {
                if (selectedCards[i].Pile?.Type != PileType.Hand)
                {
                    selectedCards.RemoveAt(i);
                    removedAny = true;
                }
            }
        }

        if (SelectedContainerField?.GetValue(hand) is NSelectedHandCardContainer container &&
            GodotObject.IsInstanceValid(container))
        {
            var staleHolders = container.Holders
                .Where(h => GodotObject.IsInstanceValid(h) && h.CardModel?.Pile?.Type != PileType.Hand)
                .ToArray();
            if (staleHolders.Length > 0)
            {
                removedAny = true;
                foreach (var holder in staleHolders)
                    RemoveSelectedHolderWithoutReturningToHand(container, holder);
                RefreshSelectedPositionsMethod?.Invoke(container, null);
            }
        }

        if (UpgradePreviewField?.GetValue(hand) is { } previewObj)
        {
            var cardProp = previewObj.GetType().GetProperty("Card");
            if (cardProp?.GetValue(previewObj) is CardModel previewCard && previewCard.Pile?.Type != PileType.Hand)
            {
                removedAny = true;
                cardProp.SetValue(previewObj, null);
                if (UpgradePreviewContainerField?.GetValue(hand) is CanvasItem previewContainer &&
                    GodotObject.IsInstanceValid(previewContainer))
                {
                    previewContainer.Visible = false;
                }
            }
        }

        if (removedAny)
            RefreshHandSelectionState(hand);
    }

    private static void RemoveSelectedHolderWithoutReturningToHand(NSelectedHandCardContainer container, NCardHolder holder)
    {
        if (holder.CardNode is { } cardNode && GodotObject.IsInstanceValid(cardNode))
        {
            holder.Clear();
            cardNode.QueueFreeSafely();
        }

        if (holder.GetParent() is { } parent && GodotObject.IsInstanceValid(parent))
            parent.RemoveChildSafely(holder);

        holder.QueueFreeSafely();
    }

    private static void RefreshHandSelectionState(NPlayerHand hand)
    {
        UpdateVisibilityMethod?.Invoke(hand, null);
        RefreshLayoutMethod?.Invoke(hand, null);
        RefreshConfirmMethod?.Invoke(hand, null);

        // If no cards are selected and no eligible cards remain in hand, resolve empty instead of softlocking.
        int selectedCount = (SelectedCardsField?.GetValue(hand) as List<CardModel>)?.Count ?? 0;
        if (selectedCount > 0)
            return;

        var filter = SelectionFilterField?.GetValue(hand) as Func<CardModel, bool>;
        var holders = HoldersProp?.GetValue(hand) as IEnumerable<NHandCardHolder> ?? hand.ActiveHolders;
        bool anyEligibleInHand = holders.Any(h =>
            GodotObject.IsInstanceValid(h) &&
            h.CardModel is { } c &&
            c.Pile?.Type == PileType.Hand &&
            (filter?.Invoke(c) ?? true));

        if (!anyEligibleInHand &&
            SelectionTcsField?.GetValue(hand) is TaskCompletionSource<IEnumerable<CardModel>> tcs)
        {
            tcs.TrySetResult(Array.Empty<CardModel>());
        }
    }
}

[HarmonyPatch(typeof(NPlayerHand), nameof(NPlayerHand.Remove))]
internal static class OstyHandRemoveDuringSelectionPatch
{
    private static bool Prefix(NPlayerHand __instance, CardModel card)
    {
        if (!__instance.IsInCardSelection)
            return true;

        bool wasInSelection = HandSelectionEvictionHelper.TryEvictRemovedCardFromSelection(__instance, card);
        // If the card was moved into _selectedHandCardContainer, it is no longer in CardHolderContainer;
        // skipping original Remove avoids throwing InvalidOperationException("Could not find card holder").
        if (wasInSelection && __instance.GetCardHolder(card) is null)
            return false;

        return true;
    }
}

[HarmonyPatch(typeof(NPlayerHand), "RevalidateSelectionAfterStateChange")]
internal static class OstyHandRevalidateSelectionPatch
{
    private static void Postfix(NPlayerHand __instance) =>
        HandSelectionEvictionHelper.EvictAllCardsNoLongerInHand(__instance);
}
