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
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyCrackedBoneNeedle() : OstyCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy,
    "osty_cracked_bone_needle", fallbackPortrait: "osty_bone_boomerang"), ITossBehaviorCard
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(6, ValueProp.Move), new DynamicVar("Vulnerable", 1)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("TOSS"), HoverTipFactory.FromPower<VulnerablePower>()];

    bool ITossBehaviorCard.ForceAllEnemiesOnToss => true;

    async Task ITossBehaviorCard.OnAfterTossedAsync(TossResolutionContext context)
    {
        if (Owner.Creature.CombatState is not { } combat || CombatManager.Instance.IsOverOrEnding)
            return;
        foreach (var enemy in combat.HittableEnemies.ToArray())
            await PowerCmd.Apply<VulnerablePower>(context.Choice, enemy, Number("Vulnerable"), Owner.Creature, this);
    }

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return Hit(context, play);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3);
        Upgrade("Vulnerable", 1);
    }
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyDislocateSlam() : OstyCard(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy,
    "osty_dislocate_slam", fallbackPortrait: "bone_toss")
{
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(7, ValueProp.Move), new DamageVar("SecondDamage", 7, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("BONE_MASS_POWER"), BoneTips.For("COLLAPSE")];
    private protected override bool IsConditionalEffectActive => CombatState is not null && Bone > 0;

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await Hit(context, play);
        if (!Bearer.IsAlive || CombatManager.Instance.IsOverOrEnding)
            return;
        int spent = await StripAll(context);
        if (spent > 0 && Bearer.IsAlive && play.Target is { IsAlive: true } && !CombatManager.Instance.IsOverOrEnding)
            await Attack(play, DynamicVars["SecondDamage"].BaseValue).Targeting(play.Target).Execute(context);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2);
        Upgrade("SecondDamage", 3);
    }
}
