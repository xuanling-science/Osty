using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Models;

namespace Osty.Mechanics;

internal sealed class GripTossCombatState
{
    public const int BaseGripCap = 3;
    public const int MaxGripCap = 5;

    public CardModel?[] FingerSlots { get; } = new CardModel?[MaxGripCap];
    public int RawGripCap { get; set; } = BaseGripCap;
    public int EffectiveGripCap => Math.Min(MaxGripCap, RawGripCap);
    public int ExtraGripCapTossDamageBonus => Math.Max(0, EffectiveGripCap - BaseGripCap) * 3
        + Math.Max(0, RawGripCap - MaxGripCap) * 3;
    public int OverflowTossDamageBonus => ExtraGripCapTossDamageBonus;
    public int TossesThisCombat { get; set; }
    public int TossesThisTurn { get; set; }
    public int GlobalBoneChunkTossBonus { get; set; }
    public int Count => FingerSlots.Count(card => card is not null);
    public int FreeSlots => EffectiveGripCap - Count;
    public Dictionary<CardModel, int> PermanentTossBonus { get; } = new(ReferenceEqualityComparer.Instance);
    public HashSet<CardModel> BoomerangReturnedThisTurn { get; } = new(ReferenceEqualityComparer.Instance);
    public HashSet<CardModel> KeptByIronGripThisTurn { get; } = new(ReferenceEqualityComparer.Instance);
    public bool SpecialCardTossDrewThisTurn { get; set; }
    public bool SlipHandDrewThisTurn { get; set; }
    public bool MoldChunkDrewThisCombat { get; set; }
    public bool FirstGripThisTurnTriggered { get; set; }
    public bool FirstGrippedTossThisTurnTriggered { get; set; }
    public bool BoneGlueUsed { get; set; }
    public bool TurnEndFinishedThisTurn { get; set; }

    public CardModel[] GrippedCards() => FingerSlots.OfType<CardModel>().ToArray();
    public int SlotOf(CardModel card) => Array.FindIndex(FingerSlots, candidate => ReferenceEquals(candidate, card));

    public void BeginTurn()
    {
        TossesThisTurn = 0;
        SpecialCardTossDrewThisTurn = false;
        SlipHandDrewThisTurn = false;
        FirstGripThisTurnTriggered = false;
        FirstGrippedTossThisTurnTriggered = false;
        TurnEndFinishedThisTurn = false;
        BoomerangReturnedThisTurn.Clear();
        KeptByIronGripThisTurn.Clear();
    }
}
