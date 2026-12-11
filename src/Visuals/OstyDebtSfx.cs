using System;
using MegaCrit.Sts2.Core.Commands;
using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;

namespace Osty.Visuals;

internal static class OstyDebtSfx
{
    private const string GainEnergy = "event:/sfx/ui/gain_energy";
    private const string Summon = "event:/sfx/characters/necrobinder/necrobinder_summon";
    private const string CardTransform = "event:/sfx/ui/cards/card_transform";
    private const string QueenCast = "event:/sfx/enemy/enemy_attacks/queen/queen_cast";
    private const string ChainBreak = "event:/sfx/ui/timeline/ui_timeline_unlock";
    private const string OstyDie = "event:/sfx/characters/osty/osty_die";
    private const string Debuff = "event:/sfx/debuff";
    private const string BlockGain = "event:/sfx/block_gain";
    private const string SoulFlame = "event:/sfx/enemy/enemy_attacks/spectral_knight/spectral_knight_soul_flame";

    public static void PlayLoan()
    {
        SfxCmd.Play(GainEnergy, 0.78f);
        SfxCmd.Play(Summon, 0.42f);
    }

    public static void PlayRepay() => SfxCmd.Play(CardTransform, 0.65f);
    public static void ChainLock() => SfxCmd.Play(QueenCast, 0.72f);
    public static void ChainUnlock() => SfxCmd.Play(ChainBreak, 0.78f);

    public static void DebtCollect(int index)
    {
        SfxCmd.Play(OstyDie, 0.65f);
        SfxCmd.Play(Debuff, 0.55f);
    }

    public static void ClearBurst()
    {
        SfxCmd.Play(BlockGain, 0.72f);
        SfxCmd.Play(Summon, 0.55f);
    }

    public static void UsuryProc(int index) =>
        SfxCmd.Play(SoulFlame, Math.Min(0.95f, 0.65f + 0.05f * index));

    public static void ExecutionBurst(int count) =>
        SfxCmd.Play(VanillaOsty.ostyAttackSfx, Math.Min(1.0f, 0.78f + 0.05f * count));
}
