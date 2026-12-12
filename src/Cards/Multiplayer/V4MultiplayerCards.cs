using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;

namespace Osty.Cards;

/// <summary>
/// 这是啥？扔了（替换《借壁重拳》）：罕见攻击，1费。
/// 造成4(7)点伤害。选择另一名玩家的1张手牌，向目标掷出。
/// </summary>
[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBorrowedWallPunch() : OstyCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy,
    "osty_borrowed_wall_punch", fallbackPortrait: "titan_palm")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(4, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("TOSS")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        var combat = Bearer.CombatState;
        Player? chosenAlly = null;
        CardModel? lentCard = null;

        // Step 1: Osty chooses an ally (if multiple have throwable cards) and peeks their live hand to pick 1 card to Toss.
        if (combat is not null && !CombatManager.Instance.IsOverOrEnding)
        {
            static bool CanLendToToss(CardModel card) => card is not OstyBoneCocoon;
            var eligibleAllies = combat.Players
                .Where(p => p != Owner && p.Creature.IsAlive &&
                    p.PlayerCombatState is not null &&
                    PileType.Hand.GetPile(p).Cards.Any(CanLendToToss))
                .ToArray();

            if (eligibleAllies.Length == 1)
                chosenAlly = eligibleAllies[0];
            else if (eligibleAllies.Length > 1)
            {
                var picked = await OstyAllyChoiceHelper.ChooseAlliesAsync(
                    context, Owner, eligibleAllies, min: 0, max: 1, promptKey: "OSTY-SELECT_ALLY_TOSS");
                chosenAlly = picked.FirstOrDefault();
            }

            if (chosenAlly is not null && chosenAlly.Creature.IsAlive &&
                chosenAlly.PlayerCombatState is not null &&
                !CombatManager.Instance.IsOverOrEnding &&
                PileType.Hand.GetPile(chosenAlly).Cards.Any(CanLendToToss))
            {
                lentCard = await OstyAllyHandPeekService.SelectAllyCardToTossAsync(
                    context, Owner, chosenAlly, CanLendToToss);
            }
        }

        // Step 2: Settle body attack.
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Hit(context, play);

        // Step 3: If enemies remain alive and lent card is still in ally's hand, throw it as Osty (ungripped).
        if (lentCard is null || chosenAlly is null || combat is null ||
            CombatManager.Instance.IsOverOrEnding || combat.HittableEnemies.Count == 0)
            return;
        if (!chosenAlly.Creature.IsAlive || lentCard.Pile?.Type != PileType.Hand || lentCard.Owner != chosenAlly)
            return;

        await GripTossService.TossCardFromThrowerAsync(context, Owner, lentCard, preferredTarget: play.Target);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3);
}

/// <summary>
/// 共业清算（替换《搭把手！》）：罕见攻击，2费，全体敌人，单段。
/// 对所有敌人造成8(10)点伤害。所有存活玩家的抽牌堆、手牌和弃牌堆中，每有1张状态或诅咒牌，伤害增加2点（最多计8/10张）。
/// </summary>
[Pool(typeof(RibwrightCardPool))]
public sealed class OstyLendAHand() : OstyCard(2, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies,
    "osty_lend_a_hand", fallbackPortrait: "osty_hold_on")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(8),
        new ExtraDamageVar(2),
        new DynamicVar("Cap", 8),
        new BoneDamageVar(static card => CountTeamDirtyCards(card))
            .WithMultiplier(static (card, _) => CountTeamDirtyCards(card))
    ];

    internal static int CountTeamDirtyCards(CardModel card)
    {
        var combat = card.Owner.Creature.CombatState;
        if (combat is null || !CombatManager.Instance.IsInProgress)
            return 0;

        int cap = card.DynamicVars.ContainsKey("Cap") ? card.DynamicVars["Cap"].IntValue : 8;
        var seen = new HashSet<CardModel>(ReferenceEqualityComparer.Instance);
        foreach (var player in combat.Players)
        {
            if (!player.Creature.IsAlive)
                continue;
            foreach (PileType pileType in new[] { PileType.Draw, PileType.Hand, PileType.Discard })
            {
                foreach (var c in pileType.GetPile(player).Cards)
                {
                    if (c.Type is CardType.Status or CardType.Curse && !BoneCocoonService.IsSuspended(combat, c))
                        seen.Add(c);
                }
            }
        }

        return Math.Min(cap, seen.Count);
    }

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        // Freeze snapshot count at play time and compute single-hit AoE base damage.
        int count = CountTeamDirtyCards(this);
        decimal baseDamage = DynamicVars.CalculationBase.BaseValue + DynamicVars.ExtraDamage.BaseValue * count;
        return HitAll(context, play, baseDamage);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(2);
        Upgrade("Cap", 2);
    }
}

/// <summary>
/// 联合骨契（替换《连带担保》）：罕见技能，1(0)费，消耗。
/// 选择至多2名其他玩家，在其抽牌堆中各随机洗入1张借骨；打出这些借骨产生的骨债由你承担。
/// </summary>
[Pool(typeof(RibwrightCardPool))]
public sealed class OstyJointGuarantor() : OstyCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_joint_guarantor", fallbackPortrait: "osty_sign_bone_pact")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Targets", 2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneLoan>(), HoverTipFactory.FromCard<OstyBoneDebt>()];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var combat = Bearer.CombatState;
        if (combat is null || CombatManager.Instance.IsOverOrEnding)
            return;

        var eligible = combat.Players.Where(p => p != Owner && p.Creature.IsAlive).ToArray();
        if (eligible.Length == 0)
            return;

        int maxTargets = Number("Targets");
        Player[] chosen = eligible.Length == 1
            ? eligible
            : await OstyAllyChoiceHelper.ChooseAlliesAsync(
                context, Owner, eligible, min: 1, max: maxTargets, promptKey: "OSTY-SELECT_ALLY_LOAN");

        foreach (var ally in chosen)
        {
            if (!ally.Creature.IsAlive || CombatManager.Instance.IsOverOrEnding)
                continue;
            await OstyBoneLoan.ShuffleIntoDrawAsync(ally, Owner);
        }
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

/// <summary>
/// 骨掌温养（替换《弹幕援护》）：稀有技能，1(0)费，消耗，目标单体队友。
/// 另一名玩家可将1张手牌封存为你的骨茧，立即温养并在你回合末再温养（最多3次）：直接伤害/格挡+2(3)，否则下次少花1费。
/// </summary>
[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCoveringBarrage() : OstyCard(1, CardType.Skill, CardRarity.Rare, TargetType.AnyAlly,
    "osty_covering_barrage", fallbackPortrait: "osty_rain_of_knuckles")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Bonus", 2), new DynamicVar("MaxSteps", BoneCocoonService.MaxIncubationsPerCard)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneCocoon>(), BoneTips.For("INCUBATE"), BoneTips.For("GRIP")];

    protected override bool IsPlayable
    {
        get
        {
            if (Bearer.CombatState is not { } combat || !CombatManager.Instance.IsInProgress)
                return true;
            if (BoneCocoonService.HasCocoon(Owner))
                return false;
            return combat.Players.Any(p => BoneCocoonService.CanInitiate(Owner, p, this));
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        if (play.Target?.Player is not { } ally || !BoneCocoonService.CanInitiate(Owner, ally, this))
            return;

        var prefs = new CardSelectorPrefs(new LocString("gameplay_ui", "OSTY-SELECT_COCOON_SEAL"), 0, 1);
        var selected = await CardSelectCmd.FromHand(context, ally, prefs, BoneCocoonService.CanSealCard, this);
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var sealedCard = selected.FirstOrDefault();
        if (sealedCard is null || CombatManager.Instance.IsOverOrEnding)
            return;

        await BoneCocoonService.SealCardAsync(context, Owner, ally, sealedCard, Number("Bonus"));
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
        Upgrade("Bonus", 1);
    }
}

/// <summary>
/// 认个主先（替换《骨肉同心》）：稀有能力，2(1)费，目标单体队友。
/// 绑定另一名玩家。敌人攻击该玩家时，你的骨量替其承受剩余攻击伤害。每回合该玩家打出的前5张牌各使你增生1。
/// </summary>
[Pool(typeof(RibwrightCardPool))]
public sealed class OstySharedMarrow() : OstyCard(2, CardType.Power, CardRarity.Rare, TargetType.AnyAlly,
    "osty_shared_marrow", fallbackPortrait: "calcify")
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Limit", SharedMarrowPower.PlaysPerTurnLimit), new DynamicVar("Grow", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("GROW"), BoneTips.For("BONE_MASS_POWER")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this, play.Target);
        var target = play.Target;
        if (target is null && Bearer.CombatState is { } combat)
        {
            var aliveAllies = combat.Players
                .Where(p => p != Owner && p.Creature.IsAlive)
                .Select(p => p.Creature)
                .ToArray();
            if (aliveAllies.Length > 0)
                target = Owner.RunState.Rng.CombatTargets.NextItem(aliveAllies);
        }
        if (target is null || !target.IsAlive)
            return;

        var power = Bearer.GetPower<SharedMarrowPower>()
            ?? await PowerCmd.Apply<SharedMarrowPower>(context, Bearer, 1, Bearer, this);
        power?.BindAlly(target);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}
