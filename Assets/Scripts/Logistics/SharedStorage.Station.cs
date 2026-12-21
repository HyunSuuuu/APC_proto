using System.Collections.Generic;
using APC.Data;
using APC.Interaction;
using APC.Orders;
using APC.Rail;

namespace APC.Logistics
{
    /// <summary>
    /// 역의 싣는 자리(StationIn) · 내리는 자리(StationOut) 규칙 (전체 맵, Full_설계 3.2). 상자는 출처(Origin)를 그대로 지닌 채 지나간다 —
    /// 사람은 내리는 자리에서 자기 일 출처의 상자만 집는다 (하차 = 분류 전, 보관 = 분류됨, 상차 = 적재함에서 꺼냄).
    /// </summary>
    public sealed partial class SharedStorage
    {
        public bool IsStation => kind is StorageKind.StationIn or StorageKind.StationOut;

        RailStation station;
        RailStation Station => station != null ? station : station = GetComponentInParent<RailStation>(true);

        /// <summary>그 번호 상자를 꺼낸다 (기차 · 역이 옮길 때).</summary>
        internal Cargo TakeAt(int index)
        {
            var cargo = Take(index);
            count.Value = pile.Count;
            return cargo;
        }

        /// <summary>내리는 자리에서 이 사람이 지금 집을 상자 (최근 것부터). 없으면 −1.</summary>
        int FindInStation(Interactor who, InteractionZone at)
        {
            if (kind != StorageKind.StationOut) return -1;
            for (var i = pile.Count - 1; i >= 0; i--)
            {
                var origin = pile.Items[i].Origin;
                if (who != null && (who.WorkOrigin != CargoOrigin.None && who.WorkOrigin != origin || !who.CanPickOrigin(origin))) continue;
                if (RoomBeyondStation(pile.Items[i], who, at) > 0) return i;
            }
            return -1;
        }

        /// <summary>여기서 들고 가면 놓을 자리 수. 기차 · 역에 있는 상자는 빼지 않는다 — 이 상자가 바로 그 수에 들어 있다.</summary>
        static int RoomBeyondStation(Cargo cargo, Interactor who, InteractionZone at)
        {
            var item = cargo.Item;
            var held = cargo.Unsorted ? CarriedIndex.HeldByPlayer(who, null, default, unsortedOnly: true) : CarriedIndex.HeldByPlayer(who, item, cargo.Origin);
            var own = who != null ? who.Reserved(at, item) : 0;
            return cargo.Origin switch
            {
                CargoOrigin.Unscanned => ScanAllowance() + RailStation.UnsortedInTransit - held,
                CargoOrigin.Storage => StationShelfRoom(item, who) + own - held,
                CargoOrigin.Shelf => OrderService.Instance != null ? OrderService.Instance.GetDemand(item) + RailStation.InTransit(item, CargoOrigin.Shelf) - held : 0,
                _ => 0,
            };
        }

        static int StationShelfRoom(ItemDefinition item, Interactor who)
            => ShelfAllowanceFor(who, item) + RailStation.InTransit(item, CargoOrigin.Storage) + RailStation.InTransit(item, CargoOrigin.Shelf);

        /// <summary>보관 알바 예약용 (PlanForShelves의 역 쪽): 분류된 상자를 품목별로 max개까지.</summary>
        int PlanInStation(int max, Dictionary<ItemDefinition, int> plan)
        {
            var total = 0;
            for (var i = pile.Count - 1; i >= 0 && total < max && kind == StorageKind.StationOut; i--)
            {
                var item = pile.Items[i].Item;
                if (pile.Items[i].Origin != CargoOrigin.Storage || SkipPlanned(item)) continue;
                plan.TryGetValue(item, out var taken);
                if (StationShelfRoom(item, null) - taken <= 0) continue;
                plan[item] = taken + 1;
                total++;
            }
            return total;
        }
    }
}
