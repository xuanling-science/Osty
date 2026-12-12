using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using Osty.Character;
using Osty.Mechanics;
using Osty.Relics;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyPoke() : CustomCardModel(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy)
{
    public override string CustomPortraitPath => "res://Osty/portraits/starter_poke.res";
    protected override HashSet<CardTag> CanonicalTags => [CardTag.Strike];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(6, ValueProp.Move)];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play).Targeting(play.Target!).Execute(context);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyDefend() : CustomCardModel(1, CardType.Skill, CardRarity.Basic, TargetType.Self)
{
    public override bool GainsBlock => true;
    public override string CustomPortraitPath => "res://Osty/portraits/starter_defend.res";
    protected override HashSet<CardTag> CanonicalTags => [CardTag.Defend];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(5, ValueProp.Move)];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBodyguard() : OstyCard(1, CardType.Skill, CardRarity.Basic, TargetType.Self, "bodyguard",
    useOfficialArt: true)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [Growth(5)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("GROW")];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        await CreatureCmd.TriggerAnim(Owner.Creature, "Cast", Owner.Character.CastAnimDelay);
        await Grow(context, Number("Grow"));
    }

    protected override void OnUpgrade() => DynamicVars["Grow"].UpgradeValueBy(3);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyUnleash() : CustomCardModel(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy), ITranscendenceCard
{
    public CardModel GetTranscendenceTransformedCard() => ModelDb.Card<OstyBoneRampage>();
    public override string CustomPortraitPath => "res://images/packed/card_portraits/necrobinder/unleash.png";
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER")];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(6),
        new ExtraDamageVar(1),
        new BoneDamageVar(static card => BoneRubbingRelic.EffectiveUnleashBone(card))
            .WithMultiplier(static (card, _) => BoneRubbingRelic.EffectiveUnleashBone(card))
    ];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var state = BoneMassService.State(Owner.Creature);
        state.PlayedUnleashOrRampageThisTurn = true;
        var rubbing = !state.BoneRubbingUsedThisTurn
            ? Owner.Relics.OfType<BoneRubbingRelic>().FirstOrDefault()
            : null;
        await DamageCmd.Attack(DynamicVars.CalculatedDamage).FromCard(this, play).Targeting(play.Target!).Execute(context);
        if (rubbing is not null)
        {
            state.BoneRubbingUsedThisTurn = true;
            rubbing.MarkUsedThisTurn();
            rubbing.Flash();
            Owner.PlayerCombatState?.RecalculateCardValues();
        }
    }

    protected override void OnUpgrade() => DynamicVars.CalculationBase.UpgradeValueBy(3);

}
