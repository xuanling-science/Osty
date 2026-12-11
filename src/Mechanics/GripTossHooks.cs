using System.Collections.Generic;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;

namespace Osty.Mechanics;

[HarmonyPatch(typeof(CardModel), nameof(CardModel.ShouldRetainThisTurn), MethodType.Getter)]
internal static class GripRetainPatch
{
    private static void Postfix(CardModel __instance, ref bool __result)
    {
        if (!__result && __instance.IsMutable)
            __result = GripTossService.IsGripped(__instance) || BoneDebtService.IsChained(__instance);
    }
}

[HarmonyPatch(typeof(CardPile), nameof(CardPile.RemoveInternal))]
internal static class GripLeaveHandPatch
{
    private static void Postfix(CardPile __instance, CardModel card)
    {
        if (__instance.Type == PileType.Hand)
        {
            GripTossService.Release(card);
            BoneDebtService.UnchainOnLeaveHand(card);
            if (card is Cards.OstyBoneCocoon cocoon)
                BoneCocoonService.OnCocoonLeftHand(cocoon);
        }
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.BeforeSideTurnEnd))]
internal static class GripBeforeSideTurnEndPatch
{
    private static void Postfix(CombatSide side, IEnumerable<Creature> participants, ref Task __result)
    {
        if (side != CombatSide.Player)
            return;
        __result = ResolveTurnEndStageOne(__result, participants);
    }

    private static async Task ResolveTurnEndStageOne(Task original, IEnumerable<Creature> participants)
    {
        await original;
        var context = new ThrowingPlayerChoiceContext();
        foreach (Creature creature in participants)
        {
            if (creature.Player is not { } player || !creature.IsAlive || CombatManager.Instance.IsOverOrEnding)
                continue;
            if (GripTossService.ExistingState(creature) is { } state)
                await GripTossService.FinishTurnAsync(context, player, state);
        }
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.BeforeFlush))]
internal static class BoneDebtBeforeFlushPatch
{
    private static void Postfix(Player player, ref Task __result)
    {
        __result = ResolveStageTwo(__result, player);
    }

    private static async Task ResolveStageTwo(Task original, Player player)
    {
        await original;
        if (!CombatManager.Instance.IsOverOrEnding && player.Creature.IsAlive)
            await BoneDebtService.CollectTurnEndDebtsAsync(new ThrowingPlayerChoiceContext(), player);
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardExhausted))]
internal static class BoneDebtAfterExhaustPatch
{
    private static void Postfix(PlayerChoiceContext choiceContext, CardModel card, ref Task __result)
    {
        if (card is Cards.OstyBoneDebt)
            __result = HandleAfterExhaust(__result, choiceContext, card);
    }

    private static async Task HandleAfterExhaust(Task original, PlayerChoiceContext choiceContext, CardModel card)
    {
        await original;
        await BoneDebtService.OnCardExhaustedAsync(choiceContext, card);
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterCardChangedPiles))]
internal static class BoneDebtChainOnEnterHandPatch
{
    private static void Postfix(CardModel card, ref Task __result)
    {
        if (card is Cards.OstyBoneDebt && card.Pile?.Type == PileType.Hand)
            BoneDebtService.OnDebtEnteredHand(card);
        if (card is Cards.OstyBoneCocoon cocoon && card.Pile?.Type is PileType.Discard or PileType.Draw)
            __result = ExhaustStrayCocoonAsync(__result, cocoon);
    }

    private static async Task ExhaustStrayCocoonAsync(Task original, Cards.OstyBoneCocoon cocoon)
    {
        await original;
        if (CombatManager.Instance.IsOverOrEnding)
            return;
        var ctx = new ThrowingPlayerChoiceContext();
        await BoneCocoonService.HatchAsync(ctx, cocoon);
        if (!CombatManager.Instance.IsOverOrEnding &&
            cocoon.Pile?.Type is PileType.Discard or PileType.Draw)
        {
            await CardCmd.Exhaust(ctx, cocoon);
        }
    }
}
