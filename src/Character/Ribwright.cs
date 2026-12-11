using System.Collections.Generic;
using System.Linq;
using BaseLib.Abstracts;
using Godot;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;
using Osty.Cards;
using Osty.Relics;

namespace Osty.Character;

public sealed class Ribwright : PlaceholderCharacterModel
{
    internal static readonly Color CollectibleOutlineColor = new("9852C7");

    // BaseLib resolves the placeholder resources from the installed game.
    public override string PlaceholderID => "defect";
    public override string CustomEnergyCounterPath => "res://Osty/scenes/osty_energy_counter.tscn";
    public override Color EnergyLabelOutlineColor => new("5B2C83");
    public override string CustomVisualPath => "res://Osty/scenes/osty_battle.tscn";
    public override string CustomRestSiteAnimPath => "res://Osty/scenes/osty_rest_site.tscn";
    public override string CustomMerchantAnimPath => "res://Osty/scenes/osty_merchant.tscn";
    public override string CustomCharacterSelectBg => "res://Osty/scenes/osty_character_select.tscn";
    public override string CustomIconPath => "res://Osty/scenes/osty_character_icon.tscn";
    public override string CustomIconTexturePath => "res://Osty/icons/osty.ctex";
    public override string CustomIconOutlineTexturePath => "res://Osty/icons/osty_outline.res";
    public override string CustomArmPointingTexturePath => "res://Osty/icons/osty_point.ctex";
    public override string CustomArmPaperTexturePath => "res://Osty/icons/osty_paper.ctex";
    public override string CustomArmRockTexturePath => "res://Osty/icons/osty_rock.ctex";
    public override string CustomArmScissorsTexturePath => "res://Osty/icons/osty_scissors.ctex";
    public override string CustomCharacterSelectIconPath => "res://Osty/icons/osty_roster.ctex";
    public override string CustomCharacterSelectLockedIconPath => CustomCharacterSelectIconPath;
    public override string CustomMapMarkerPath => CustomIconTexturePath;
    public override string CharacterSelectSfx => ModelDb.Character<Necrobinder>().CharacterSelectSfx;
    public override string CharacterTransitionSfx => ModelDb.Character<Necrobinder>().CharacterTransitionSfx;
    public override string CustomAttackSfx => VanillaOsty.ostyAttackSfx;
    public override string CustomCastSfx => "event:/sfx/characters/necrobinder/necrobinder_summon";
    public override string CustomDeathSfx => ModelDb.Monster<VanillaOsty>().DeathSfx;
    public override float AttackAnimDelay => VanillaOsty.attackerAnimDelay;
    public override Color NameColor => new("3CD6B8");
    public override Color MapDrawingColor => new("6F2DA8");
    public override Color RemoteTargetingLineColor => new("B47CFF");
    public override CharacterGender Gender => CharacterGender.Neutral;
    public override int StartingHp => 75;
    public override int StartingGold => 99;
    public override int MaxEnergy => 3;
    public override int BaseOrbSlotCount => 0;

    public override CardPoolModel CardPool => ModelDb.CardPool<RibwrightCardPool>();
    public override RelicPoolModel RelicPool => ModelDb.RelicPool<RibwrightRelicPool>();
    public override PotionPoolModel PotionPool => ModelDb.PotionPool<RibwrightPotionPool>();
    public override IReadOnlyList<RelicModel> StartingRelics => [ModelDb.Relic<PhalanxCore>()];

    public override CreatureAnimator GenerateAnimator(MegaSprite controller, Creature creature) =>
        ModelDb.Monster<VanillaOsty>().GenerateAnimator(controller);

    public override IEnumerable<CardModel> StartingDeck =>
        Enumerable.Repeat<CardModel>(ModelDb.Card<OstyPoke>(), 4)
            .Concat(Enumerable.Repeat<CardModel>(ModelDb.Card<OstyDefend>(), 4))
            .Append(ModelDb.Card<OstyBodyguard>())
            .Append(ModelDb.Card<OstyUnleash>());
}
