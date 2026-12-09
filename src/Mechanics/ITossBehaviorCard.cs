using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace Osty.Mechanics;

internal interface ITossBehaviorCard
{
    CardType EffectiveTossType => ((CardModel)this).Type;
    int ExtraTossDamage => 0;
    bool ExhaustOnToss => false;
    bool ForceAllEnemiesOnToss => false;
    Task OnAfterTossedAsync(TossResolutionContext context) => Task.CompletedTask;
}

internal readonly record struct TossResolutionContext(PlayerChoiceContext Choice, GripTossCombatState State,
    bool KeptInHand, bool WaiveDebtTossPenalty = false, bool WasExhausted = false,
    bool WasGripped = false, bool IsReTossEcho = false);
