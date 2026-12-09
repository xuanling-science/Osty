using System.Collections.Generic;
using System.Threading.Tasks;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Rooms;
using Osty.Cards;
using Osty.Character;

namespace Osty.Relics;

[Pool(typeof(RibwrightRelicPool))]
public sealed class DebtCollectorSeal() : OstyRelic("debt_collector_seal", separateLargeIcon: true, fallbackIcon: "sharpened_phalanx"), IOstyTurnStatusRelic
{
    public override RelicRarity Rarity => RelicRarity.Rare;
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<OstyBoneDebt>(), BoneTips.For("GROW")];

    public void OnPlayerTurnBegin() => Status = RelicStatus.Active;
    internal void MarkUsedThisTurn() => Status = RelicStatus.Normal;

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}
