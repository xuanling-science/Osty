using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Cards;
using Osty.Visuals;

namespace Osty.Mechanics;

internal enum CocoonIncubationCategory
{
    StorageOnly,
    DirectDamage,
    DirectBlock,
    EnergyDiscount
}

internal sealed class IncubationRecord(CocoonIncubationCategory category)
{
    public CocoonIncubationCategory Category { get; } = category;
    public int TotalIncubations { get; set; }
    public int DamageBonus { get; set; }
    public int BlockBonus { get; set; }
    public int NextPlayEnergyDiscount { get; set; }
}

internal sealed class BoneCocoonCombatState
{
    public Dictionary<CardModel, IncubationRecord> Records { get; } = new(ReferenceEqualityComparer.Instance);
    public HashSet<CardModel> SuspendedCards { get; } = new(ReferenceEqualityComparer.Instance);
    public Dictionary<Player, List<CardModel>> PendingReviveReturns { get; } = new();
    public Dictionary<CardModel, HashSet<Creature>> ActivePlayFirstHitTargets { get; } = new(ReferenceEqualityComparer.Instance);
    public Dictionary<CardModel, HashSet<Creature>> ActivePlayFirstBlockTargets { get; } = new(ReferenceEqualityComparer.Instance);
}

internal static class BoneCocoonService
{
    public const int MaxIncubationsPerCard = 3;

    private static readonly ConditionalWeakTable<ICombatState, BoneCocoonCombatState> States = new();

    public static BoneCocoonCombatState State(ICombatState combat) => States.GetOrCreateValue(combat);

    public static BoneCocoonCombatState? ExistingState(ICombatState? combat) =>
        combat is not null && States.TryGetValue(combat, out var state) ? state : null;

    public static bool HasCocoon(Player holder) =>
        GripTossService.ExistingState(holder.Creature)?.HasCocoonInHand == true ||
        PileType.Hand.GetPile(holder).Cards.OfType<OstyBoneCocoon>().Any(c => !c.IsHatched);

    public static bool IsSuspended(ICombatState? combat, CardModel card) =>
        ExistingState(combat)?.SuspendedCards.Contains(card) == true;

    public static IncubationRecord? GetRecord(ICombatState? combat, CardModel card)
    {
        if (combat is null || card.IsClone)
            return null;
        return ExistingState(combat)?.Records.TryGetValue(card, out var rec) == true ? rec : null;
    }

    public static CocoonIncubationCategory Classify(CardModel card)
    {
        if (card.Type is CardType.Status or CardType.Curse)
            return CocoonIncubationCategory.StorageOnly;

        if (card.Type == CardType.Attack)
        {
            bool hasDirectDamage = card.DynamicVars.ContainsKey("Damage") ||
                card.DynamicVars.ContainsKey("CalculationBase") ||
                card.DynamicVars.ContainsKey("CalculatedDamage");
            return hasDirectDamage ? CocoonIncubationCategory.DirectDamage : CocoonIncubationCategory.EnergyDiscount;
        }

        if (card.Type == CardType.Skill)
        {
            bool hasDirectBlock = card.GainsBlock || card.DynamicVars.ContainsKey("Block");
            return hasDirectBlock ? CocoonIncubationCategory.DirectBlock : CocoonIncubationCategory.EnergyDiscount;
        }

        if (card.Type == CardType.Power)
            return CocoonIncubationCategory.EnergyDiscount;

        return CocoonIncubationCategory.StorageOnly;
    }

    public static bool CanSealCard(CardModel card) =>
        card is not OstyBoneCocoon && card.Pile?.Type == PileType.Hand;

    public static bool CanInitiate(Player osty, Player ally, CardModel? initiatingCard = null)
    {
        if (osty == ally || !osty.Creature.IsAlive || !ally.Creature.IsAlive)
            return false;
        if (CombatManager.Instance.IsOverOrEnding)
            return false;
        if (CombatManager.Instance.IsPlayerReadyToEndTurn(ally))
            return false;
        if (HasCocoon(osty))
            return false;
        int otherHandCount = PileType.Hand.GetPile(osty).Cards.Count(c => !ReferenceEquals(c, initiatingCard));
        if (otherHandCount >= 10)
            return false;
        return PileType.Hand.GetPile(ally).Cards.Any(CanSealCard);
    }

    public static async Task<OstyBoneCocoon?> SealCardAsync(PlayerChoiceContext context, Player osty, Player ally,
        CardModel sealedCard, int stepBonus)
    {
        var combat = osty.Creature.CombatState;
        if (combat is null || CombatManager.Instance.IsOverOrEnding)
            return null;
        if (!osty.Creature.IsAlive || !ally.Creature.IsAlive || HasCocoon(osty))
            return null;
        if (PileType.Hand.GetPile(osty).Cards.Count >= 10)
            return null;
        if (!CanSealCard(sealedCard) || sealedCard.Owner != ally)
            return null;

        var cState = State(combat);
        if (!cState.SuspendedCards.Add(sealedCard))
            return null;

        // Release any Grip on the original owner and suspend from hand WITHOUT triggering Discard/Exhaust/Ethereal/Burn
        // and WITHOUT detaching the card from CombatState so it can hatch back cleanly.
        GripTossService.Release(sealedCard);
        BoneDebtService.UnchainOnLeaveHand(sealedCard);
        var allyHand = PileType.Hand.GetPile(ally);
        allyHand.RemoveInternal(sealedCard);
        allyHand.InvokeContentsChanged();

        // Create Bone Cocoon in Osty's hand and attach to dedicated cocoon grip slot.
        var cocoon = (OstyBoneCocoon)combat.CreateCard<OstyBoneCocoon>(osty);
        cocoon.BindSealed(sealedCard, ally, stepBonus);
        await CardPileCmd.AddGeneratedCardToCombat(cocoon, PileType.Hand, osty);

        if (cocoon.Pile?.Type != PileType.Hand)
        {
            await HatchAsync(context, cocoon);
            return null;
        }

        GripTossService.State(osty.Creature).DedicatedCocoonSlot = cocoon;
        OstyGripTossSfx.Grip();

        // Immediate incubation (+1)
        IncubateCard(combat, cocoon);
        return cocoon;
    }

    public static void IncubateAtTurnEnd(Creature osty)
    {
        if (!osty.IsAlive || osty.CombatState is not { } combat || CombatManager.Instance.IsOverOrEnding)
            return;
        if (GripTossService.ExistingState(osty)?.DedicatedCocoonSlot is { } cocoon &&
            !cocoon.IsHatched && cocoon.Pile?.Type == PileType.Hand)
        {
            IncubateCard(combat, cocoon);
        }
    }

    private static void IncubateCard(ICombatState combat, OstyBoneCocoon cocoon)
    {
        if (cocoon.SealedCard is not { } sealedCard || cocoon.IsHatched)
            return;

        var cState = State(combat);
        if (!cState.Records.TryGetValue(sealedCard, out var rec))
        {
            rec = new IncubationRecord(Classify(sealedCard));
            cState.Records[sealedCard] = rec;
        }

        if (rec.TotalIncubations < MaxIncubationsPerCard)
        {
            rec.TotalIncubations++;
            switch (rec.Category)
            {
                case CocoonIncubationCategory.DirectDamage:
                    rec.DamageBonus += cocoon.IncubationStepBonus;
                    break;
                case CocoonIncubationCategory.DirectBlock:
                    rec.BlockBonus += cocoon.IncubationStepBonus;
                    break;
                case CocoonIncubationCategory.EnergyDiscount:
                    if (!sealedCard.EnergyCost.CostsX && sealedCard.EnergyCost.Canonical >= 0)
                        rec.NextPlayEnergyDiscount += 1;
                    break;
                case CocoonIncubationCategory.StorageOnly:
                default:
                    break;
            }
        }

        cocoon.RefreshSummary();
    }

    public static Task HatchAsync(PlayerChoiceContext context, OstyBoneCocoon cocoon)
    {
        if (cocoon.HatchTask is not null)
            return cocoon.HatchTask;
        if (cocoon.IsHatched)
            return Task.CompletedTask;

        cocoon.IsHatched = true;
        cocoon.HatchTask = HatchInternalAsync(context, cocoon);
        return cocoon.HatchTask;
    }

    private static async Task HatchInternalAsync(PlayerChoiceContext context, OstyBoneCocoon cocoon)
    {
        var ostyCreature = cocoon.Owner.Creature;
        if (GripTossService.ExistingState(ostyCreature) is { } gripState &&
            ReferenceEquals(gripState.DedicatedCocoonSlot, cocoon))
        {
            gripState.DedicatedCocoonSlot = null;
        }

        var sealedCard = cocoon.SealedCard;
        var ally = cocoon.SealedOwner;
        cocoon.ClearSealed();

        if (sealedCard is not null && ally is not null)
        {
            var combat = ostyCreature.CombatState ?? ally.Creature.CombatState;
            if (combat is not null)
            {
                var cState = State(combat);
                cState.SuspendedCards.Remove(sealedCard);

                if (!CombatManager.Instance.IsOverOrEnding)
                {
                    if (ally.Creature.IsAlive)
                    {
                        await CardPileCmd.Add(sealedCard, PileType.Draw, CardPilePosition.Top);
                        ally.PlayerCombatState?.RecalculateCardValues();
                    }
                    else
                    {
                        if (!cState.PendingReviveReturns.TryGetValue(ally, out var list))
                        {
                            list = [];
                            cState.PendingReviveReturns[ally] = list;
                        }
                        if (!list.Contains(sealedCard))
                            list.Add(sealedCard);
                    }
                }
            }
        }

        // Never leave a hatched empty cocoon polluting Discard/Draw piles (e.g., if discarded or overflowed).
        if (!CombatManager.Instance.IsOverOrEnding &&
            cocoon.Pile is { Type: PileType.Discard or PileType.Draw })
        {
            await CardCmd.Exhaust(context, cocoon);
        }
    }

    public static void OnCocoonLeftHand(OstyBoneCocoon cocoon)
    {
        if (cocoon.IsHatched)
            return;
        _ = HatchAsync(new ThrowingPlayerChoiceContext(), cocoon);
    }

    public static async Task HatchAllForHolderAsync(PlayerChoiceContext context, Creature holder)
    {
        if (holder.Player is not { PlayerCombatState: not null } player)
            return;
        var cocoons = new List<OstyBoneCocoon>();
        if (GripTossService.ExistingState(holder)?.DedicatedCocoonSlot is { } slotCocoon)
            cocoons.Add(slotCocoon);
        foreach (var pileType in new[] { PileType.Hand, PileType.Discard, PileType.Draw, PileType.Exhaust })
        {
            foreach (var c in pileType.GetPile(player).Cards.OfType<OstyBoneCocoon>())
            {
                if ((!c.IsHatched || c.HatchTask is { IsCompleted: false }) && !cocoons.Contains(c))
                    cocoons.Add(c);
            }
        }
        foreach (var c in cocoons)
            await HatchAsync(context, c);
    }

    public static async Task FlushPendingReviveReturnsAsync(Player ally)
    {
        if (!ally.Creature.IsAlive || ally.Creature.CombatState is not { } combat || CombatManager.Instance.IsOverOrEnding)
            return;
        if (ExistingState(combat) is not { } cState ||
            !cState.PendingReviveReturns.TryGetValue(ally, out var list) || list.Count == 0)
            return;

        var toReturn = list.ToArray();
        list.Clear();
        foreach (var card in toReturn)
            await CardPileCmd.Add(card, PileType.Draw, CardPilePosition.Top);
        ally.PlayerCombatState?.RecalculateCardValues();
    }

    public static string FormatBonus(IncubationRecord? rec)
    {
        if (rec is null)
            return new LocString("gameplay_ui", "OSTY-COCOON_STORAGE").GetFormattedText();

        switch (rec.Category)
        {
            case CocoonIncubationCategory.DirectDamage when rec.DamageBonus > 0:
            {
                var loc = new LocString("gameplay_ui", "OSTY-COCOON_BONUS_DMG");
                loc.Add("Amount", rec.DamageBonus);
                return loc.GetFormattedText();
            }
            case CocoonIncubationCategory.DirectBlock when rec.BlockBonus > 0:
            {
                var loc = new LocString("gameplay_ui", "OSTY-COCOON_BONUS_BLK");
                loc.Add("Amount", rec.BlockBonus);
                return loc.GetFormattedText();
            }
            case CocoonIncubationCategory.EnergyDiscount when rec.NextPlayEnergyDiscount > 0:
            {
                var loc = new LocString("gameplay_ui", "OSTY-COCOON_BONUS_COST");
                loc.Add("Amount", rec.NextPlayEnergyDiscount);
                return loc.GetFormattedText();
            }
            default:
                return new LocString("gameplay_ui", "OSTY-COCOON_STORAGE").GetFormattedText();
        }
    }

    // --- Hook dispatch helpers ---

    public static void OnBeforeCardPlayed(ICombatState combat, CardPlay cardPlay)
    {
        var card = cardPlay.Card;
        if (GetRecord(combat, card) is not { } rec)
            return;
        var cState = State(combat);
        if (rec.Category == CocoonIncubationCategory.DirectDamage && rec.DamageBonus > 0)
            cState.ActivePlayFirstHitTargets[card] = new HashSet<Creature>();
        if (rec.Category == CocoonIncubationCategory.DirectBlock && rec.BlockBonus > 0)
            cState.ActivePlayFirstBlockTargets[card] = new HashSet<Creature>();
    }

    public static void OnAfterCardPlayed(ICombatState combat, CardPlay cardPlay)
    {
        var card = cardPlay.Card;
        if (ExistingState(combat) is not { } cState)
            return;
        cState.ActivePlayFirstHitTargets.Remove(card);
        cState.ActivePlayFirstBlockTargets.Remove(card);
        if (!card.IsClone && cState.Records.TryGetValue(card, out var rec) &&
            rec.Category == CocoonIncubationCategory.EnergyDiscount && rec.NextPlayEnergyDiscount > 0)
        {
            rec.NextPlayEnergyDiscount = 0;
            card.InvokeEnergyCostChanged();
            card.Owner.PlayerCombatState?.RecalculateCardValues();
        }
    }

    public static int GetDamageAddition(ICombatState? combat, CardModel? cardSource, Creature? target, ValueProp props)
    {
        if (combat is null || cardSource is null || !props.HasFlag(ValueProp.Move))
            return 0;
        var rec = GetRecord(combat, cardSource);
        if (rec is not { Category: CocoonIncubationCategory.DirectDamage, DamageBonus: > 0 })
            return 0;

        // During preview (not actively executing or target == null), show the bonus on the card face.
        var cState = ExistingState(combat);
        if (cState is not null && target is not null &&
            cState.ActivePlayFirstHitTargets.TryGetValue(cardSource, out var hitSet) &&
            hitSet.Contains(target))
        {
            return 0;
        }
        return rec.DamageBonus;
    }

    public static void MarkTargetDamaged(ICombatState combat, CardModel? cardSource, Creature? target, ValueProp props)
    {
        if (cardSource is null || target is null || !props.HasFlag(ValueProp.Move))
            return;
        if (ExistingState(combat)?.ActivePlayFirstHitTargets.TryGetValue(cardSource, out var hitSet) == true)
            hitSet.Add(target);
    }

    public static int GetBlockAddition(ICombatState? combat, CardModel? cardSource, Creature? target, ValueProp props)
    {
        if (combat is null || cardSource is null || !props.HasFlag(ValueProp.Move))
            return 0;
        var rec = GetRecord(combat, cardSource);
        if (rec is not { Category: CocoonIncubationCategory.DirectBlock, BlockBonus: > 0 })
            return 0;

        var cState = ExistingState(combat);
        if (cState is not null && target is not null &&
            cState.ActivePlayFirstBlockTargets.TryGetValue(cardSource, out var blockSet) &&
            blockSet.Contains(target))
        {
            return 0;
        }
        return rec.BlockBonus;
    }

    public static void MarkTargetBlocked(ICombatState combat, CardModel? cardSource, Creature? target, ValueProp props)
    {
        if (cardSource is null || target is null || !props.HasFlag(ValueProp.Move))
            return;
        if (ExistingState(combat)?.ActivePlayFirstBlockTargets.TryGetValue(cardSource, out var blockSet) == true)
            blockSet.Add(target);
    }

    public static decimal ApplyEnergyDiscount(ICombatState? combat, CardModel card, decimal currentCost)
    {
        if (combat is null || card.EnergyCost.CostsX || currentCost <= 0)
            return currentCost;
        var rec = GetRecord(combat, card);
        if (rec is not { Category: CocoonIncubationCategory.EnergyDiscount, NextPlayEnergyDiscount: > 0 })
            return currentCost;
        return Math.Max(0m, currentCost - rec.NextPlayEnergyDiscount);
    }
}
