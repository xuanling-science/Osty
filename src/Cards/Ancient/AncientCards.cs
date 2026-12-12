using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using Osty.Character;
using Osty.Mechanics;
using Osty.Powers;
using Osty.Relics;

namespace Osty.Cards;

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyOssuaryDecree() : OstyCard(2, CardType.Power, CardRarity.Ancient, TargetType.Self,
    "osty_ossuary_decree", fallbackPortrait: "osty_bone_creditor")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [BoneTips.For("STRIP"), BoneTips.For("BONE_MASS_POWER")];

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        return PowerCmd.Apply<OssuaryDecreePower>(context, Bearer, 1, Bearer, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

[Pool(typeof(RibwrightCardPool))]
public sealed class OstyBoneRampage() : OstyCard(1, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy,
    "osty_bone_rampage", fallbackPortrait: "titan_palm")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [BoneTips.For("BONE_MASS_POWER")];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(10),
        new ExtraDamageVar(2),
        new BoneDamageVar(static card => BoneRubbingRelic.EffectiveUnleashBone(card))
            .WithMultiplier(static (card, _) => BoneRubbingRelic.EffectiveUnleashBone(card))
    ];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        global::Osty.Visuals.OstyCardMotion.Play(this);
        var state = BoneMassService.State(Bearer);
        state.PlayedUnleashOrRampageThisTurn = true;
        var rubbing = !state.BoneRubbingUsedThisTurn
            ? Owner.Relics.OfType<BoneRubbingRelic>().FirstOrDefault()
            : null;
        await HitCalculated(context, play);
        if (rubbing is not null)
        {
            state.BoneRubbingUsedThisTurn = true;
            rubbing.MarkUsedThisTurn();
            rubbing.Flash();
            Owner.PlayerCombatState?.RecalculateCardValues();
        }
    }

    protected override void OnUpgrade() => DynamicVars.CalculationBase.UpgradeValueBy(4);
}
