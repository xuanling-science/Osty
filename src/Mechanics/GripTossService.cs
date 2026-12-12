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
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Powers;
using Osty.Relics;
using Osty.Visuals;

namespace Osty.Mechanics;

internal static class GripTossService
{
    private static readonly ConditionalWeakTable<ICombatState, ConditionalWeakTable<Creature, GripTossCombatState>> States = new();

    public static GripTossCombatState State(Creature owner) =>
        States.GetOrCreateValue(owner.CombatState ?? throw new InvalidOperationException("Grip is combat-only."))
            .GetOrCreateValue(owner);

    public static GripTossCombatState? ExistingState(Creature? owner) =>
        owner?.CombatState is { } combat && States.TryGetValue(combat, out var players) &&
        players.TryGetValue(owner, out var state) ? state : null;

    public static IReadOnlyList<CardModel> Hand(Player player) => PileType.Hand.GetPile(player).Cards;
    public static int TossesThisCombat(Creature? owner) =>
        owner?.CombatState is not null && CombatManager.Instance.IsInProgress
            ? ExistingState(owner)?.TossesThisCombat ?? 0
            : 0;
    public static int TossesThisTurn(Creature? owner) =>
        owner?.CombatState is not null && CombatManager.Instance.IsInProgress
            ? ExistingState(owner)?.TossesThisTurn ?? 0
            : 0;
    public static bool CanToss(Creature owner) =>
        owner.IsAlive && !CombatManager.Instance.IsOverOrEnding && owner.CombatState is { HittableEnemies.Count: > 0 };

    public static bool IsFingerGripped(CardModel card) =>
        card.Pile?.Type == PileType.Hand && ExistingState(card.Owner.Creature) is { } state && state.SlotOf(card) >= 0;

    public static bool IsGripped(CardModel card)
    {
        if (card.Pile?.Type != PileType.Hand || ExistingState(card.Owner.Creature) is not { } state)
            return false;
        return state.SlotOf(card) >= 0 || ReferenceEquals(state.DedicatedCocoonSlot, card);
    }

    public static void Release(CardModel card)
    {
        if (ExistingState(card.Owner.Creature) is not { } state)
            return;
        int slot = state.SlotOf(card);
        if (slot >= 0)
            state.FingerSlots[slot] = null;
        if (ReferenceEquals(state.DedicatedCocoonSlot, card))
            state.DedicatedCocoonSlot = null;
    }

    public static async Task<bool> GripAsync(PlayerChoiceContext context, CardModel card)
    {
        var player = card.Owner;
        var owner = player.Creature;
        if (owner.CombatState is null || !owner.IsAlive || card.Pile?.Type != PileType.Hand)
            return false;

        var state = State(owner);
        if (state.SlotOf(card) >= 0)
            return false;
        int slot = Array.IndexOf(state.FingerSlots, null, 0, state.EffectiveGripCap);
        if (slot < 0)
            return false;

        state.FingerSlots[slot] = card;
        OstyGripTossSfx.Grip();
        state.FirstGripThisTurnTriggered = true;
        return await Task.FromResult(true);
    }

    public static void Expand(Creature owner, int amount)
    {
        var state = State(owner);
        int previousCap = state.EffectiveGripCap;
        state.RawGripCap += amount;
        if (state.EffectiveGripCap > previousCap)
            OstyGripTossSfx.Sprout();
    }

    public static int CoatBonus(CardModel card) =>
        ExistingState(card.Owner.Creature)?.PermanentTossBonus.GetValueOrDefault(card) ?? 0;

    public static void Coat(CardModel card, int amount)
    {
        var state = State(card.Owner.Creature);
        state.PermanentTossBonus[card] = CoatBonus(card) + amount;
        OstyGripTossSfx.Coat();
    }

    public static CardType TossType(CardModel card) => (card as ITossBehaviorCard)?.EffectiveTossType ?? card.Type;

    public static int BaseTossDamage(CardModel card, bool gripped, int externalBonus = 0, Creature? throwerOverride = null)
    {
        var owner = throwerOverride ?? card.Owner.Creature;
        var state = ExistingState(owner);
        int boneBonus = TossType(card) == CardType.Attack ? BoneMassService.Current(owner) / 2 : 0;
        int coatBonus = throwerOverride is null || throwerOverride == card.Owner.Creature ? CoatBonus(card) : 0;
        int damage = (gripped ? 10 : 5) + boneBonus + coatBonus + externalBonus
            + (state?.ExtraGripCapTossDamageBonus ?? 0)
            + ((card as ITossBehaviorCard)?.ExtraTossDamage ?? 0)
            + (card is Cards.OstyBoneChunk ? (state?.GlobalBoneChunkTossBonus ?? 0) : 0);
        if (gripped && owner.GetPower<PowerPitchPower>() is { } pitch && pitch.Amount > 0)
            damage *= 1 + pitch.Amount;
        return damage;
    }

    public static int PreviewTossDamage(CardModel card)
    {
        var player = card.Owner;
        var owner = player.Creature;
        int damage = BaseTossDamage(card, IsGripped(card));
        return (int)Math.Max(0, Hook.ModifyDamage(player.RunState, owner.CombatState, null, owner, damage,
            ValueProp.Move, null, null, ModifyDamageHookType.All, CardPreviewMode.Normal, out _));
    }

    public static CardModel[] SampleCards(Player player, IEnumerable<CardModel> candidates, int count)
    {
        var remaining = candidates.ToList();
        var selected = new List<CardModel>();
        while (selected.Count < count && remaining.Count > 0)
        {
            int index = player.RunState.Rng.CombatCardSelection.NextInt(remaining.Count);
            selected.Add(remaining[index]);
            remaining.RemoveAt(index);
        }
        return selected.ToArray();
    }

    public static async Task TossSequenceAsync(PlayerChoiceContext context, IEnumerable<CardModel> cards,
        Creature? target = null, float interval = 0.10f) =>
        await TossSequenceWithOptionsAsync(context, cards, target, interval, waiveDebtTossPenalty: false);

    public static async Task TossSequenceWithOptionsAsync(PlayerChoiceContext context, IEnumerable<CardModel> cards,
        Creature? target = null, float interval = 0.10f, bool waiveDebtTossPenalty = false, int externalBonusDamage = 0)
    {
        int index = 0;
        foreach (var card in cards)
        {
            if (!CanToss(card.Owner.Creature))
                break;
            if (card.Pile?.Type != PileType.Hand)
                continue;
            if (index > 0)
                await Cmd.Wait(interval);
            if (await TossCardInternalAsync(context, card, target, externalBonusDamage: externalBonusDamage,
                    sequenceIndex: index, waiveDebtTossPenalty: waiveDebtTossPenalty))
                index++;
        }
    }

    public static Task<bool> TossCardAsync(PlayerChoiceContext context, CardModel card, Creature? preferredTarget = null,
        int externalBonusDamage = 0, bool forceAllEnemies = false, int sequenceIndex = 0) =>
        TossCardInternalAsync(context, card, preferredTarget, externalBonusDamage, forceAllEnemies, sequenceIndex,
            waiveDebtTossPenalty: false);

    public static Task<bool> TossCardFromThrowerAsync(PlayerChoiceContext context, Player thrower, CardModel card,
        Creature? preferredTarget = null, int externalBonusDamage = 0, bool forceAllEnemies = false,
        int sequenceIndex = 0) =>
        TossCardInternalAsync(context, card, preferredTarget, externalBonusDamage, forceAllEnemies, sequenceIndex,
            waiveDebtTossPenalty: false, isReTossEcho: false, overrideWasGripped: false, throwerOverride: thrower);

    public static async Task<bool> TossCardInternalAsync(PlayerChoiceContext context, CardModel card, Creature? preferredTarget = null,
        int externalBonusDamage = 0, bool forceAllEnemies = false, int sequenceIndex = 0, bool waiveDebtTossPenalty = false,
        bool isReTossEcho = false, bool? overrideWasGripped = null, Player? throwerOverride = null)
    {
        var cardOwner = card.Owner;
        var throwerPlayer = throwerOverride ?? cardOwner;
        var owner = throwerPlayer.Creature;
        bool crossOwner = throwerPlayer != cardOwner;
        if ((!isReTossEcho && card.Pile?.Type != PileType.Hand) || !CanToss(owner))
            return false;

        var combat = owner.CombatState!;
        var state = State(owner);
        bool wasGripped = overrideWasGripped ?? (!crossOwner && !isReTossEcho && IsGripped(card));
        var behavior = card as ITossBehaviorCard;
        CardType type = TossType(card);
        bool special = type is CardType.Power or CardType.Status or CardType.Curse;
        int damage = BaseTossDamage(card, wasGripped, externalBonusDamage, owner);
        bool kept = false;
        var trajectory = OstyTossVisual.Capture(card, owner);
        bool wasExhausted = false;
        bool triggerEcho = false;

        if (!isReTossEcho)
        {
            if (owner.GetPower<IronGripTurnPower>() is { Amount: > 0 } ironGrip)
            {
                int retainedCount = state.KeptByIronGripThisTurn.GetValueOrDefault(card);
                if (retainedCount < ironGrip.Amount)
                {
                    state.KeptByIronGripThisTurn[card] = retainedCount + 1;
                    kept = true;
                }
            }
            if (kept)
                OstyTossVisual.Retained(owner, card);
            else if (behavior?.ExhaustOnToss == true)
            {
                bool deferDebtConsume = card is Cards.OstyBoneDebt && !waiveDebtTossPenalty;
                if (deferDebtConsume)
                    BoneDebtService.State(cardOwner.Creature).SuppressAutoDebtConsumeDispatch = true;
                try
                {
                    await CardCmd.Exhaust(context, card);
                    wasExhausted = true;
                }
                finally
                {
                    if (deferDebtConsume)
                        BoneDebtService.State(cardOwner.Creature).SuppressAutoDebtConsumeDispatch = false;
                }
            }
            else
                await DiscardWithoutPlayingAsync(context, card, combat);

            if (owner.GetPower<ReTossPower>() is { Amount: > 0 } reToss)
            {
                reToss.ShowTrigger();
                await PowerCmd.Decrement(reToss);
                triggerEcho = true;
            }
        }

        if (owner.CombatState != combat || combat.HittableEnemies.Count == 0)
            return true;

        state.TossesThisCombat++;
        state.TossesThisTurn++;
        throwerPlayer.PlayerCombatState?.RecalculateCardValues();

        var enemies = combat.HittableEnemies;
        var thousandHands = owner.GetPower<ThousandHandsFakePower>();
        bool allEnemies = forceAllEnemies || special || behavior?.ForceAllEnemiesOnToss == true || thousandHands is not null;
        if (thousandHands is not null && !forceAllEnemies && !special && behavior?.ForceAllEnemiesOnToss != true)
            thousandHands.ShowTrigger();
        IReadOnlyList<Creature> targets = allEnemies ? enemies.ToArray()
            : [preferredTarget is not null && enemies.Contains(preferredTarget)
                ? preferredTarget : throwerPlayer.RunState.Rng.CombatTargets.NextItem(enemies)!];
        if (card is Osty.Cards.OstyTombColossus && !isReTossEcho)
            OstyCardMotion.Play(owner, nameof(Osty.Cards.OstyTombColossus));
        OstyGripTossSfx.Throw(sequenceIndex, kept);
        OstyTossVisual.Throw(trajectory, targets, type);
        OstyGripTossSfx.Impact(allEnemies);
        // The attack property applies Strength, Weak and Vulnerable. Omitting cardSource bypasses Colossus Form.
        await CreatureCmd.Damage(context, targets, damage, ValueProp.Move, owner);
        if (owner.CombatState != combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return true;

        if (type == CardType.Skill)
        {
            OstyGripTossSfx.Grow();
            await BoneMassService.GrowAsync(context, owner, 3);
        }
        if (special && !state.SpecialCardTossDrewThisTurn)
        {
            state.SpecialCardTossDrewThisTurn = true;
            await CardPileCmd.Draw(context, 1, throwerPlayer);
        }
        if (behavior is not null)
            await behavior.OnAfterTossedAsync(new(context, state, kept, waiveDebtTossPenalty, wasExhausted, wasGripped, isReTossEcho));
        if (!crossOwner && wasGripped && !state.FirstGrippedTossThisTurnTriggered)
        {
            state.FirstGrippedTossThisTurnTriggered = true;
            if (throwerPlayer.Relics.OfType<ReturningKnuckle>().FirstOrDefault() is { } knuckle &&
                !CombatManager.Instance.IsOverOrEnding)
                await knuckle.RecoverEnergyAsync();
        }
        if (triggerEcho && owner.CombatState == combat && CanToss(owner))
        {
            await Cmd.Wait(0.08f);
            await TossCardInternalAsync(context, card, preferredTarget, externalBonusDamage, forceAllEnemies,
                sequenceIndex, waiveDebtTossPenalty, isReTossEcho: true, overrideWasGripped: wasGripped,
                throwerOverride: throwerOverride);
        }
        return true;
    }

    private static async Task DiscardWithoutPlayingAsync(PlayerChoiceContext context, CardModel card, ICombatState combat)
    {
        if (!card.IsSlyThisTurn)
        {
            await CardCmd.Discard(context, card);
            return;
        }

        // The stock discard command immediately autoplays Sly cards. Preserve discard hooks and history
        // while moving these specific projectiles straight to the discard pile.
        var pile = PileType.Discard.GetPile(card.Owner);
        await CardPileCmd.Add(card, pile);
        CombatManager.Instance.History.CardDiscarded(combat, card);
        await Hook.AfterCardDiscarded(combat, context, card);
        pile.InvokeContentsChanged();
    }

    public static async Task FinishTurnAsync(PlayerChoiceContext context, Player player, GripTossCombatState state)
    {
        if (state.TurnEndFinishedThisTurn)
            return;
        state.TurnEndFinishedThisTurn = true;

        BoneCocoonService.IncubateAtTurnEnd(player.Creature);

        int count = state.TurnEndGrippedCount;
        if (count == 0)
            return;
        await BoneMassService.GrowAsync(context, player.Creature, count);
        if (player.Creature.GetPower<WarmPalmBonePower>() is { } palm)
            await palm.BlockAtTurnEndAsync(count);
        if (player.Creature.GetPower<EmberBetweenFingersPower>() is { } ember)
        {
            ember.ShowTrigger();
            foreach (var card in state.AllGrippedCards())
                Coat(card, ember.Amount);
        }
        if (player.Creature.GetPower<FullGraspPower>() is { } fullGrasp)
            await fullGrasp.TriggerAtTurnEndAsync(context, count);
    }
}
