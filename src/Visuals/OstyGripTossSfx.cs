using System;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Saves;

namespace Osty.Visuals;

internal static class OstyGripTossSfx
{
    private const string Summon = "event:/sfx/characters/necrobinder/necrobinder_summon";
    private const string CardMove = "event:/sfx/ui/cards/card_movement_B_into_draw";
    private const string SoulFlame = "event:/sfx/enemy/enemy_attacks/spectral_knight/spectral_knight_soul_flame";

    public static void Grip() => PlayCustom("sfx_grip_finger_curl", 1, CardMove);
    public static void Grow() => SfxCmd.Play(Summon, 0.62f);
    public static void Sprout() => SfxCmd.Play(Summon);
    public static void Chunk() => SfxCmd.Play(CardMove);
    public static void Crush() => SfxCmd.Play("event:/sfx/characters/osty/osty_die", 0.7f);
    public static void Coat() => PlayCustom("sfx_ghostflame_coat", 1, SoulFlame);
    public static void Boomerang() => PlayCustom("sfx_boomerang_whoosh", 1, CardMove);

    public static void Throw(int index, bool kept)
    {
        if (kept)
            PlayCustom("sfx_grip_finger_curl", 0.85f, CardMove);
        else
            PlayCustom("sfx_grip_finger_open_toss", 1f + 0.06f * Math.Min(index, 4), VanillaOsty.ostyAttackSfx);
    }

    public static void Impact(bool special) => SfxCmd.Play(special ? SoulFlame : VanillaOsty.ostyAttackSfx, 0.75f);

    internal static float PlaybackVolume(float master, float sfx) =>
        Mathf.Clamp(master, 0, 1) * Mathf.Clamp(sfx, 0, 1);

    private static void PlayCustom(string name, float pitch, string fallback)
    {
        if (NonInteractiveMode.IsActive || NCombatRoom.Instance is not { } room ||
            !GodotObject.IsInstanceValid(room) || !room.IsInsideTree())
            return;
        try
        {
            var settings = SaveManager.Instance.SettingsSave;
            float volume = PlaybackVolume(settings.VolumeMaster, settings.VolumeSfx);
            if (volume == 0)
                return;
            var path = $"res://Osty/audio/{name}.res";
            if (ResourceLoader.Exists(path) && ResourceLoader.Load<AudioStreamOggVorbis>(path) is { } stream)
            {
                var player = new AudioStreamPlayer
                {
                    Stream = stream,
                    PitchScale = pitch,
                    // FMOD squares each settings slider; match its curve and leave room for impacts.
                    VolumeDb = Mathf.LinearToDb(volume * volume * 0.62f)
                };
                SceneTree? tree = null;
                void ApplySettings()
                {
                    if (!GodotObject.IsInstanceValid(player) || !player.IsInsideTree())
                    {
                        if (tree is not null)
                            tree.ProcessFrame -= ApplySettings;
                        return;
                    }
                    var current = SaveManager.Instance.SettingsSave;
                    float gain = PlaybackVolume(current.VolumeMaster, current.VolumeSfx);
                    if (gain == 0)
                    {
                        player.Stop();
                        player.QueueFree();
                        return;
                    }
                    player.VolumeDb = Mathf.LinearToDb(gain * gain * 0.62f);
                }
                player.TreeExiting += () =>
                {
                    if (tree is not null)
                    {
                        tree.ProcessFrame -= ApplySettings;
                        tree = null;
                    }
                };
                player.Finished += player.QueueFree;
                room.AddChild(player);
                if (player.IsInsideTree() && player.GetTree() is { } activeTree)
                {
                    tree = activeTree;
                    tree.ProcessFrame += ApplySettings;
                }
                player.Play();
                return;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[Osty] Audio {name} fell back to FMOD: {ex.Message}");
        }
        SfxCmd.Play(fallback, 0.7f);
    }
}
