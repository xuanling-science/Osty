using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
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
        while (!CombatManager.Instance.IsOverOrEnding)
        {
            int count = Math.Min(max, GripTossService.Hand(Owner).Count(Eligible));
            if (count <= 0)
                return [];
            var prefs = new CardSelectorPrefs(new LocString("gameplay_ui", $"OSTY-{prompt}"),
                optional ? 0 : 1, count);
            var picked = (await CardSelectCmd.FromHand(context, Owner, prefs, Eligible, this)).ToArray();
            if (picked.Length == 0)
                return [];

            var stillInHand = picked.Where(c => c.Pile?.Type == PileType.Hand).ToArray();
            if (stillInHand.Length > 0 || optional)
                return stillInHand;

            // All chosen cards left hand on the same tick (e.g. tossed by teammate's "这是啥？扔了");
            // loop so the player can pick another remaining eligible card instead of whiffing.
        }
        return [];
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
        bool delayed = this is OstyHeavyHeave or OstySlipHand;
        while (GripTossService.CanToss(Bearer))
        {
            var selected = await SelectHandAsync(context, "SELECT_TOSS");
            if (delayed)
            {
                global::Osty.Visuals.OstyCardMotion.Play(this);
                delayed = false;
            }
            var card = selected.FirstOrDefault();
            if (card is null)
                return false;

            // If a teammate's "这是啥？扔了" tossed the chosen card on the same tick before Confirm resolved,
            // let the player fall back to choosing another card remaining in hand instead of whiffing.
            if (card.Pile?.Type != PileType.Hand)
            {
                if (GripTossService.Hand(Owner).Any(c => c != this))
                    continue;
                return false;
            }

            return await GripTossService.TossCardAsync(context, card, target, bonusDamage);
        }
        if (delayed)
            global::Osty.Visuals.OstyCardMotion.Play(this);
        return false;
    }
}
