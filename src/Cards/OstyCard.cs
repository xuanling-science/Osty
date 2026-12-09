using System;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Mechanics;

namespace Osty.Cards;

public abstract class OstyCard(int cost, CardType type, CardRarity rarity, TargetType target, string portrait,
    bool useOfficialArt = false, bool showInCardLibrary = true, string? fallbackPortrait = null)
    : CustomCardModel(cost, type, rarity, target, showInCardLibrary)
{
    public override string CustomPortraitPath => ResolvePortraitPath(portrait, useOfficialArt, fallbackPortrait);

    private static string ResolvePortraitPath(string name, bool official, string? fallback)
    {
        if (official)
            return $"res://images/packed/card_portraits/necrobinder/{name}.png";
        string primary = $"res://Osty/portraits/{name}.res";
        if (string.IsNullOrEmpty(fallback) || Godot.ResourceLoader.Exists(primary))
            return primary;
        return fallback.StartsWith("res://", StringComparison.Ordinal)
            ? fallback
            : $"res://Osty/portraits/{fallback}.res";
    }
    protected Creature Bearer => Owner.Creature;
    protected int Bone => BoneMassService.Current(Bearer);
    protected override bool ShouldGlowGoldInternal => IsConditionalEffectActive;
    private protected virtual bool IsConditionalEffectActive => false;

    protected int Number(string name) => DynamicVars[name].IntValue;
    protected void Upgrade(string name, int amount) => DynamicVars[name].UpgradeValueBy(amount);
    protected Task Grow(PlayerChoiceContext context, int amount) => BoneMassService.GrowAsync(context, Bearer, amount, this);
    protected Task<bool> Strip(PlayerChoiceContext context, int amount) => BoneMassService.TryStripAsync(context, Bearer, amount);
    protected Task<int> StripAll(PlayerChoiceContext context) => BoneMassService.SpendAsync(context, Bearer, isStrip: true);
    protected Task Draw(PlayerChoiceContext context, int amount) => CardPileCmd.Draw(context, amount, Owner);
    protected Task Energy(int amount) => PlayerCmd.GainEnergy(amount, Owner);
    protected Task Block(CardPlay play, int amount) => CreatureCmd.GainBlock(Bearer, amount, ValueProp.Move, play);
    protected Task Block(CardPlay play) => CreatureCmd.GainBlock(Bearer, DynamicVars.Block, play);
    protected AttackCommand Attack(CardPlay play, decimal damage) => DamageCmd.Attack(damage).FromCard(this, play);
    protected Task<AttackCommand> Hit(PlayerChoiceContext context, CardPlay play) =>
        Attack(play, DynamicVars.Damage.BaseValue).Targeting(play.Target!).Execute(context);
    protected Task<AttackCommand> HitAll(PlayerChoiceContext context, CardPlay play, decimal amount) =>
        Attack(play, amount).TargetingAllOpponents(CombatState!).Execute(context);
    protected Task<AttackCommand> HitCalculated(PlayerChoiceContext context, CardPlay play) =>
        DamageCmd.Attack(DynamicVars.CalculatedDamage).FromCard(this, play).Targeting(play.Target!).Execute(context);

    protected static DynamicVar Growth(int amount) => new GrowthVar("Grow", amount);
    protected static DynamicVar Growth(string name, int amount) => new GrowthVar(name, amount);
    protected static DynamicVar HitCount(Func<CardModel, int> count) => new HitCountVar(count);

    private sealed class GrowthVar(string name, int amount) : DynamicVar(name, amount)
    {
        public override void UpdateCardPreview(CardModel card, CardPreviewMode mode, Creature? target, bool runGlobalHooks)
        {
            PreviewValue = card.CombatState is not null && CombatManager.Instance.IsInProgress
                ? BoneMassService.CardGrowth(card.Owner.Creature, IntValue) : IntValue;
        }
    }

    private sealed class HitCountVar(Func<CardModel, int> count) : DynamicVar("Hits", 1)
    {
        public override void UpdateCardPreview(CardModel card, CardPreviewMode mode, Creature? target, bool runGlobalHooks)
        {
            PreviewValue = card.IsMutable && CombatManager.Instance.IsInProgress &&
                (card.CombatState is not null || card.Pile?.Type == PileType.Deck) &&
                card.Owner.Creature.CombatState is not null ? count(card) : 1;
        }
    }
}

internal sealed class BoneDamageVar(Func<CardModel, int> boneFactor) : CalculatedDamageVar(ValueProp.Move)
{
    public override void UpdateCardPreview(CardModel card, CardPreviewMode mode, Creature? target, bool runGlobalHooks)
    {
        base.UpdateCardPreview(card, mode, target, runGlobalHooks);
        if (!CombatManager.Instance.IsInProgress || card.Pile?.Type != PileType.Deck ||
            card.CombatState is not null || card.IsEnchantmentPreview)
            return;

        decimal damage = Calculate(target) + GetExtraVar().BaseValue * boneFactor(card);
        if (card.Enchantment is { } enchantment)
        {
            damage += enchantment.EnchantDamageAdditive(damage, Props);
            damage *= enchantment.EnchantDamageMultiplicative(damage, Props);
        }
        PreviewValue = Math.Max(damage, 0m);
    }
}

internal static class BoneTips
{
    public static HoverTip For(string keyword) => new(
        new LocString("powers", $"OSTY-{keyword}.title"),
        new LocString("powers", $"OSTY-{keyword}.description"));
}
