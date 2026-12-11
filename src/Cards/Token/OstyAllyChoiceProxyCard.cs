using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;

namespace Osty.Cards;

[Pool(typeof(TokenCardPool))]
public sealed class OstyAllyChoiceProxyCard() : OstyCard(0, CardType.Skill, CardRarity.Token, TargetType.None,
    "osty_bone_chunk", showInCardLibrary: false)
{
    internal Player? RepresentedPlayer { get; private set; }
    private string? _allyTitle;

    public override CardPoolModel Pool => ModelDb.CardPool<TokenCardPool>();
    public override CardPoolModel VisualCardPool => ModelDb.CardPool<ColorlessCardPool>();
    public override int MaxUpgradeLevel => 0;
    public override string Title => string.IsNullOrEmpty(_allyTitle) ? base.Title : _allyTitle;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new StringVar("AllyName", "")];

    internal void BindAlly(Player ally)
    {
        RepresentedPlayer = ally;
        _allyTitle = ally.Character.Title.GetFormattedText();
        if (DynamicVars["AllyName"] is StringVar nameVar)
            nameVar.StringValue = _allyTitle;
    }

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play) => Task.CompletedTask;
}

internal static class OstyAllyChoiceHelper
{
    public static async Task<Player[]> ChooseAlliesAsync(PlayerChoiceContext context, Player chooser,
        IReadOnlyList<Player> eligible, int min, int max, string promptKey)
    {
        if (eligible.Count == 0 || max <= 0)
            return [];

        int cappedMax = Math.Min(max, eligible.Count);
        int cappedMin = Math.Min(min, cappedMax);

        // When only 1 eligible ally exists and min >= 1 (e.g. 2-player run), select directly without an extra modal.
        if (eligible.Count == 1 && cappedMin == 1 && cappedMax == 1)
            return [eligible[0]];

        var combat = chooser.Creature.CombatState;
        if (combat is null)
            return [];

        var proxies = new List<CardModel>(eligible.Count);
        foreach (var ally in eligible)
        {
            var proxy = (OstyAllyChoiceProxyCard)combat.CreateCard<OstyAllyChoiceProxyCard>(chooser);
            proxy.BindAlly(ally);
            proxies.Add(proxy);
        }

        var prefs = new CardSelectorPrefs(new LocString("gameplay_ui", promptKey), cappedMin, cappedMax);
        var chosen = await CardSelectCmd.FromSimpleGrid(context, proxies, chooser, prefs);
        return chosen.OfType<OstyAllyChoiceProxyCard>()
            .Select(p => p.RepresentedPlayer)
            .Where(p => p is not null)
            .Cast<Player>()
            .Distinct()
            .Take(cappedMax)
            .ToArray();
    }
}
