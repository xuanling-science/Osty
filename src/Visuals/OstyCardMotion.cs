using System;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Osty.Character;

namespace Osty.Visuals;

// This is a presentation-only call. No waits, random choices, or changes to combat state.
internal static class OstyCardMotion
{
    internal static void Play(CardModel card, Creature? target = null) => Play(card.Owner.Creature, card.GetType().Name, target);

    internal static Node? Controller(NCreature node) =>
        node.Visuals?.GetNodeOrNull<Node>("CardMotion");

    internal static void Play(Creature owner, string key, Creature? target = null)
    {
        if (owner.Player?.Character is not Ribwright || !owner.IsAlive ||
            NCombatRoom.Instance is not { } room || !GodotObject.IsInstanceValid(room))
            return;
        try
        {
            if (room.GetCreatureNode(owner) is { } node && GodotObject.IsInstanceValid(node) &&
                Controller(node) is { } fx && fx.IsInsideTree() && fx.HasMethod("play_card"))
            {
                if (target != null && room.GetCreatureNode(target) is { } other &&
                    GodotObject.IsInstanceValid(other) && fx is Node2D anchor)
                    fx.Call("play_card", key, anchor.ToLocal(other.VfxSpawnPosition));
                else
                    fx.Call("play_card", key);
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"Osty animation {key}: {e.Message}");
        }
    }
}
