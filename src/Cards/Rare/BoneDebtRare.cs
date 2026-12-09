using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;
using Osty.Visuals;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyDeadlineExecution() : OstyCard(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy,
    "osty_deadline_execution", fallbackPortrait: "bone_shards")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(6, ValueProp.Move), new DamageVar("PerDebt", 8, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("DEFAULT"), BoneTips.For("BONE_MASS_POWER")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        await Hit(context, play);
        if (CombatManager.Instance.IsOverOrEnding)
            return;

        var debts = BoneDebtService.HandDebts(Owner);
        int triggered = 0;
        for (int i = 0; i < debts.Length; i++)
        {
            if (CombatManager.Instance.IsOverOrEnding || !Bearer.IsAlive)
                break;
            if (await BoneDebtService.CollectSingleDebtAsync(context, Owner, debts[i], i))
                triggered++;
        }

        if (triggered > 0 && play.Target is { IsAlive: true } && !CombatManager.Instance.IsOverOrEnding)
        {
            OstyDebtSfx.ExecutionBurst(triggered);
            await Attack(play, Number("PerDebt")).WithHitCount(triggered).Targeting(play.Target).Execute(context);
        }
    }

    protected override void OnUpgrade() => Upgrade("PerDebt", 3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyMortgageBone() : OstyCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self,
    "osty_mortgage_bone", fallbackPortrait: "sever_finger")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DynamicVar("Strip", 4), new DynamicVar("Grow", 4)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("STRIP"), HoverTipFactory.FromCard<OstyBoneLoan>(), HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("GROW")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        if (!await Strip(context, Number("Strip")) || CombatManager.Instance.IsOverOrEnding)
            return;
        await OstyBoneLoan.CreateInHandAsync(Owner, 2, upgraded: IsUpgraded);
        BoneDebtService.State(Bearer).PendingMortgageGrowCharges.Enqueue(Number("Grow"));
    }

    protected override void OnUpgrade() => Upgrade("Strip", -1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBankruptcyReset() : OstyCard(1, CardType.Skill, CardRarity.Rare, TargetType.Self,
    "osty_bankruptcy_reset", fallbackPortrait: "collapse_reboot")
{
    public override bool GainsBlock => IsUpgraded;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [Growth("BaseGrow", 4), new DynamicVar("Grow", 4), new BlockVar(4, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("GROW")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        var targets = GripTossService.Hand(Owner)
            .Where(card => card != this && card.Type is CardType.Status or CardType.Curse)
            .ToArray();
        int count = 0;
        foreach (var card in targets)
        {
            if (card.Pile?.Type != PileType.Hand || CombatManager.Instance.IsOverOrEnding)
                continue;
            await CardCmd.Exhaust(context, card);
            count++;
        }
        if (CombatManager.Instance.IsOverOrEnding)
            return;

        if (count > 0)
            OstyDebtSfx.ClearBurst();
        // Single merged Grow call so Calcify / Fossil Marrow apply once.
        await Grow(context, Number("BaseGrow") + count * Number("Grow"));
        if (!CombatManager.Instance.IsOverOrEnding)
            await Draw(context, 1 + count);
        if (IsUpgraded && count > 0 && !CombatManager.Instance.IsOverOrEnding)
            await Block(play, count * Number("Block"));
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
        Upgrade("BaseGrow", 2);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBoneCreditor() : OstyCard(3, CardType.Power, CardRarity.Rare, TargetType.Self,
    "osty_bone_creditor", fallbackPortrait: "colossus_form")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Ethereal];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Loans", 2)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneLoan>(), HoverTipFactory.FromCard<OstyBoneDebt>()];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play) =>
        PowerCmd.Apply<BoneCreditorPower>(context, Bearer, Number("Loans"), Bearer, this);

    protected override void OnUpgrade() => RemoveKeyword(CardKeyword.Ethereal);
}
