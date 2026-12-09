using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using Osty.Mechanics;

namespace Osty.Cards;

public abstract class GripTossCard(int cost, CardType type, CardRarity rarity, TargetType target, string portrait,
    string? fallbackPortrait = null)
    : OstyCard(cost, type, rarity, target, portrait, fallbackPortrait: fallbackPortrait)
{
    private protected async Task<CardModel[]> SelectHandAsync(PlayerChoiceContext context, string prompt,
        int max = 1, bool optional = false, Func<CardModel, bool>? filter = null)
    {
        bool Eligible(CardModel card) => card != this && (filter?.Invoke(card) ?? true);
        int count = Math.Min(max, GripTossService.Hand(Owner).Count(Eligible));
        if (count <= 0)
            return [];
        var prefs = new CardSelectorPrefs(new LocString("gameplay_ui", $"OSTY-{prompt}"),
            optional ? 0 : 1, count);
        return (await CardSelectCmd.FromHand(context, Owner, prefs, Eligible, this)).ToArray();
    }

    private protected async Task SelectAndGripAsync(PlayerChoiceContext context, int max, bool optional = false)
    {
        int available = GripTossService.State(Bearer).FreeSlots;
        var selected = await SelectHandAsync(context, "SELECT_GRIP", Math.Min(max, available), optional,
            card => !GripTossService.IsGripped(card));
        foreach (CardModel card in selected)
            await GripTossService.GripAsync(context, card);
    }

    private protected async Task<bool> SelectAndTossAsync(PlayerChoiceContext context, Creature? target,
        int bonusDamage = 0)
    {
        if (!GripTossService.CanToss(Bearer))
            return false;
        var selected = await SelectHandAsync(context, "SELECT_TOSS");
        return selected.FirstOrDefault() is { } card &&
            await GripTossService.TossCardAsync(context, card, target, bonusDamage);
    }
}
