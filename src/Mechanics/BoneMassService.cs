using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;
using Osty.Cards;
using Osty.Character;
using Osty.Powers;
using Osty.Relics;

namespace Osty.Mechanics;

internal static class BoneMassService
{
    private static readonly ConditionalWeakTable<ICombatState, ConditionalWeakTable<Creature, BoneMassCombatState>> States = new();

    public static int Current(Creature? owner) => owner?.GetPowerAmount<BoneMassPower>() ?? 0;
    public static int MaxThisCombat(Creature? owner) => ActiveState(owner)?.MaxBoneMassThisCombat ?? 0;
    public static BoneMassCombatState? ActiveState(Creature? owner) =>
        owner?.CombatState is not null && CombatManager.Instance.IsInProgress ? State(owner) : null;

    public static bool IsEnemyAttack(Creature target, ValueProp props, Creature? dealer) =>
        dealer is not null && dealer.Side != target.Side &&
        (props & (ValueProp.Move | ValueProp.Unpowered | ValueProp.Unblockable)) == ValueProp.Move;

    /// <summary>
    /// Any blockable damage (enemy attacks, Thorns, Disintegration, Constrict, Burn, Decay, Wither, etc.)
    /// is absorbed by Bone Mass before HP. Only direct HP loss (ValueProp.Unblockable: Poison, Strangle,
    /// Beckon, Regret, Bloodletting, Bone Debt overflow, etc.) bypasses Bone Mass straight to HP.
    /// </summary>
    public static bool CanAbsorbDamage(Creature target, ValueProp props, Creature? dealer, CardModel? cardSource) =>
        !props.HasFlag(ValueProp.Unblockable);

    public static BoneMassCombatState State(Creature owner)
    {
        ICombatState combat = owner.CombatState ?? throw new InvalidOperationException("Bone Mass is combat-only.");
        return States.GetOrCreateValue(combat).GetOrCreateValue(owner);
    }

    public static int CardGrowth(Creature? owner, int amount) =>
        amount + (owner?.GetPowerAmount<CalcifyPower>() ?? 0)
            + (owner?.Player?.Relics.Count(relic => relic is FossilMarrow) ?? 0);

    public static async Task GrowAsync(PlayerChoiceContext context, Creature owner, int amount, CardModel? source = null)
    {
        if (amount <= 0 || !owner.IsAlive || owner.CombatState is not { } combat)
            return;

        if (source is not null)
            amount = CardGrowth(owner, amount);
        int previous = Current(owner);
        BoneMassPower? power = owner.GetPower<BoneMassPower>();
        if (power is null)
        {
            await PowerCmd.Apply<BoneMassPower>(context, owner, amount, owner, source);
        }
        else
        {
            power.SetAmount(checked(power.Amount + amount));
        }

        // Applying a power can outlive the combat that requested it.
        if (owner.CombatState != combat)
            return;

        int current = Current(owner);
        State(owner).RecordGrowth(current);
        owner.Player?.Relics.OfType<BoneRubbingRelic>().FirstOrDefault()?.RefreshCounter();
        owner.Player?.PlayerCombatState?.RecalculateCardValues();
        if (owner.CombatState != combat || CombatManager.Instance.IsOverOrEnding)
            return;
        if (current - previous >= 5 && owner.Player is { } player)
        {
            var helpers = PileType.Discard.GetPile(player).Cards.OfType<OstyRightHand>().ToArray();
            foreach (OstyRightHand card in helpers)
            {
                if (PileType.Hand.GetPile(player).Cards.Count >= 10)
                    break;
                await CardPileCmd.Add(card, PileType.Hand);
                card.OnReturnedFromDiscardByGrowth();
                player.PlayerCombatState?.RecalculateCardValues();
            }
        }
    }

    public static async Task<bool> TryStripAsync(PlayerChoiceContext context, Creature owner, int cost)
    {
        BoneMassPower? power = owner.GetPower<BoneMassPower>();
        if (cost <= 0 || power is null || power.Amount < cost)
            return false;

        if (owner.GetPower<OssuaryDecreePower>() is { } decree)
        {
            await TriggerFreeStripAsync(context, owner, decree);
            return true;
        }

        await LoseAsync(context, power, cost, isStrip: true);
        return true;
    }

    private static async Task TriggerFreeStripAsync(PlayerChoiceContext context, Creature owner, OssuaryDecreePower decree)
    {
        var combat = owner.CombatState;
        var state = State(owner);
        state.RecordFreeStrip();
        owner.Player?.PlayerCombatState?.RecalculateCardValues();

        if (owner.CombatState != combat || CombatManager.Instance.IsOverOrEnding || owner.Player is not { } player)
            return;

        if (player.Relics.OfType<SharpenedPhalanx>().FirstOrDefault() is { } sharpened)
        {
            sharpened.Flash();
            await HitRandomEnemyAsync(context, owner, 4);
        }
        if (owner.CombatState != combat || CombatManager.Instance.IsOverOrEnding)
            return;

        if (state.OssuaryDrawsThisTurn < 3)
        {
            state.OssuaryDrawsThisTurn++;
            decree.ShowTrigger();
            await CardPileCmd.Draw(context, decree.Amount, player);
        }
    }

    public static async Task<int> SpendAsync(PlayerChoiceContext context, Creature owner, bool isStrip,
        int limit = int.MaxValue, Func<int, Task>? beforeLossEffects = null)
    {
        BoneMassPower? power = owner.GetPower<BoneMassPower>();
        if (power is null)
        {
            if (beforeLossEffects is not null)
                await beforeLossEffects(0);
            return 0;
        }

        int consumed = Math.Min(power.Amount, limit);
        await LoseAsync(context, power, consumed, isStrip, beforeLossEffects);
        return consumed;
    }

    public static Task LoseToAttackAsync(BoneMassPower power, int absorbed) =>
        LoseAsync(new ThrowingPlayerChoiceContext(), power, absorbed, isStrip: false);

    public static async Task TriggerSimulatedCollapseAsync(PlayerChoiceContext context, Creature owner)
    {
        if (!owner.IsAlive || owner.CombatState is not { } combat || CombatManager.Instance.IsOverOrEnding)
            return;

        var state = State(owner);
        bool firstCollapse = !state.HasCollapsedThisCombat;
        state.RecordSimulatedCollapse();
        if (owner.Player?.Character is Ribwright)
            SfxCmd.Play(ModelDb.Monster<VanillaOsty>().DeathSfx);
        owner.Player?.PlayerCombatState?.RecalculateCardValues();
        await TriggerCollapseEffectsAsync(context, owner, combat, state, firstCollapse);
    }

    public static async Task FlushPendingLethalPostLossAsync(Creature owner)
    {
        if (ExistingState(owner) is not { PendingLethalPostLossCallbacks.Count: > 0 } state)
            return;
        var callbacks = state.PendingLethalPostLossCallbacks.ToArray();
        state.PendingLethalPostLossCallbacks.Clear();
        if (!owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        foreach (var callback in callbacks)
        {
            if (!owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
                break;
            await callback();
        }
    }

    public static void DiscardPendingLethalPostLoss(Creature owner)
    {
        if (ExistingState(owner) is { } state)
        {
            state.PendingIncomingHpLoss = 0;
            state.PendingLethalPostLossCallbacks.Clear();
        }
    }

    public static BoneMassCombatState? ExistingState(Creature? owner) =>
        owner?.CombatState is { } combat && States.TryGetValue(combat, out var players) &&
        players.TryGetValue(owner, out var state) ? state : null;

    private static async Task LoseAsync(PlayerChoiceContext context, BoneMassPower power, int amount, bool isStrip,
        Func<int, Task>? beforeLossEffects = null)
    {
        int previous = power.Amount;
        int current = Math.Max(0, previous - amount);
        if (current == previous)
        {
            if (beforeLossEffects is not null)
                await beforeLossEffects(0);
            return;
        }

        Creature owner = power.Owner;
        var combat = owner.CombatState;
        var state = State(owner);
        int actualLost = previous - current;
        bool firstCollapse = !state.HasCollapsedThisCombat;
        bool lethalPending = !isStrip && beforeLossEffects is null &&
            state.PendingIncomingHpLoss > 0 && state.PendingIncomingHpLoss >= owner.CurrentHp;

        power.SetAmount(current);
        state.RecordLoss(previous, current, isStrip);
        if (current == 0)
        {
            if (!lethalPending && owner.IsAlive && owner.Player?.Character is Ribwright)
                SfxCmd.Play(ModelDb.Monster<VanillaOsty>().DeathSfx);
            await PowerCmd.Remove(power);
        }
        owner.Player?.PlayerCombatState?.RecalculateCardValues();

        if (beforeLossEffects is not null)
            await beforeLossEffects(actualLost);

        if (lethalPending)
        {
            state.PendingLethalPostLossCallbacks.Add(() =>
                RunPostLossEffectsAsync(context, owner, combat, state, actualLost, isStrip, current == 0, firstCollapse, playDeathSfxOnCollapse: true));
            return;
        }

        await RunPostLossEffectsAsync(context, owner, combat, state, actualLost, isStrip, current == 0, firstCollapse, playDeathSfxOnCollapse: false);
    }

    private static async Task RunPostLossEffectsAsync(PlayerChoiceContext context, Creature owner, ICombatState? combat,
        BoneMassCombatState state, int actualLost, bool isStrip, bool collapsed, bool firstCollapse, bool playDeathSfxOnCollapse)
    {
        if (combat is null || owner.CombatState != combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        if (collapsed && playDeathSfxOnCollapse && owner.Player?.Character is Ribwright)
            SfxCmd.Play(ModelDb.Monster<VanillaOsty>().DeathSfx);

        if (owner.GetPower<NecroMasteryOstyPower>() is { } mastery)
        {
            mastery.ShowTrigger();
            await HitRandomEnemyAsync(context, owner, actualLost * mastery.Amount);
        }
        if (owner.Player is not { } player || owner.CombatState != combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        if (isStrip && player.Relics.OfType<SharpenedPhalanx>().FirstOrDefault() is { } sharpened)
        {
            sharpened.Flash();
            await HitRandomEnemyAsync(context, owner, 4);
        }
        if (isStrip && owner.CombatState == combat && owner.IsAlive && !CombatManager.Instance.IsOverOrEnding &&
            owner.GetPower<OssuaryDecreePower>() is { } decree && state.OssuaryDrawsThisTurn < 3)
        {
            state.OssuaryDrawsThisTurn++;
            decree.ShowTrigger();
            await CardPileCmd.Draw(context, decree.Amount, player);
        }
        if (actualLost > 0 && owner.CombatState == combat && owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            await TriggerStripToAmmoAsync(context, owner, actualLost);
        if (!collapsed)
            return;

        await TriggerCollapseEffectsAsync(context, owner, combat, state, firstCollapse);
    }

    private static async Task TriggerCollapseEffectsAsync(PlayerChoiceContext context, Creature owner, ICombatState combat,
        BoneMassCombatState state, bool firstCollapse)
    {
        if (owner.Player is not { } player || owner.CombatState != combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        if (owner.GetPower<ShatterSplashPower>() is { } splash &&
            combat.HittableEnemies is { Count: > 0 } splashTargets)
        {
            splash.ShowTrigger();
            await CreatureCmd.Damage(context, splashTargets.ToArray(), splash.Amount, ValueProp.Unpowered, owner);
        }
        if (owner.CombatState != combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        if (firstCollapse && player.Relics.OfType<SpareKnuckle>().FirstOrDefault() is { } spare)
        {
            spare.MarkUsed();
            spare.Flash();
            await GrowAsync(context, owner, 7);
        }
        if (owner.CombatState != combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        if (!state.OverclockedEnergyUsedThisRound &&
            player.Relics.OfType<OverclockedBoneCore>().FirstOrDefault() is { } core)
        {
            state.OverclockedEnergyUsedThisRound = true;
            core.Flash();
            if (combat.CurrentSide == owner.Side)
            {
                core.MarkUsedThisRound();
                await PlayerCmd.GainEnergy(1, player);
            }
            else
            {
                state.PendingOverclockedEnergy = true;
                core.MarkPendingEnergy();
            }
        }
        if (owner.CombatState != combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        if (owner.GetPower<UnbrokenFramePower>() is { } frame && state.UnbrokenTriggersThisTurn < frame.Amount)
        {
            state.UnbrokenTriggersThisTurn++;
            frame.ShowTrigger();
            await CardPileCmd.Draw(context, 2, player);
            if (owner.CombatState == combat && owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
            {
                if (combat.CurrentSide == owner.Side)
                    await PlayerCmd.GainEnergy(1, player);
                else
                    state.PendingNextTurnEnergy++;
            }
            if (owner.CombatState == combat && owner.IsAlive && !CombatManager.Instance.IsOverOrEnding)
                await GrowAsync(context, owner, 5);
        }
        if (owner.CombatState != combat || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;

        if (owner.GetPower<ReleaseVolleyPower>() is { } volley)
            await volley.OnCollapseAsync(context);
    }

    private static async Task TriggerStripToAmmoAsync(PlayerChoiceContext context, Creature owner, int actualLost)
    {
        if (owner.Player is not { } player || !owner.IsAlive || CombatManager.Instance.IsOverOrEnding ||
            owner.GetPower<StripToAmmoPower>() is not { } stripToAmmo)
            return;
        if (actualLost < stripToAmmo.Threshold)
            return;

        int space = 10 - PileType.Hand.GetPile(player).Cards.Count;
        int count = Math.Min(stripToAmmo.Amount, space);
        if (count <= 0)
            return;

        stripToAmmo.ShowTrigger();
        var created = await OstyBoneChunk.CreateInHandAsync(player, count, upgraded: true);
        foreach (var chunk in created)
        {
            if (CombatManager.Instance.IsOverOrEnding || !owner.IsAlive)
                break;
            if (GripTossService.State(owner).FreeSlots > 0)
                await GripTossService.GripAsync(context, chunk);
        }
    }

    private static async Task HitRandomEnemyAsync(PlayerChoiceContext context, Creature owner, int damage)
    {
        if (owner.Player is { } player && owner.CombatState?.HittableEnemies is { Count: > 0 } targets &&
            player.RunState.Rng.CombatTargets.NextItem(targets) is { } target)
        {
            await CreatureCmd.Damage(context, target, damage, ValueProp.Unpowered, owner);
        }
    }
}
