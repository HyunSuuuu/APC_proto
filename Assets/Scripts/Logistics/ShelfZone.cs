using System.Collections.Generic;
using APC.Interaction;
using APC.Orders;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 정사각형 선반 둘레 존 (GDD 7.3, 7.4). 근처에서 멈추면 내려놓기를 먼저 하고(그 품목 · 공용 보관소에서 집은 화물),
    /// 내려놓을 것이 없으면 **주문 수요만큼만** 집는다 (정차 트럭 남은 수 − 이미 들고 있는 수, GDD 8.4).
    /// 상차 시간이 아니면(2파트가 끝나 회차한 뒤) 선반에서 꺼내 들고 있던 상자도 되돌려 받는다 (M17-1, GDD 7.6). 그 자리는 들고 있는 동안 잡혀 있다(`SharedStorage.ShelfAllowance`).
    /// 검수 (M25-2): 플레이어 · 검수 알바가 존 안에 멈춰 있으면 사람마다 1개씩 `inspectSecondsPerBox`마다 검수한다. 검수된 이 색 상자만 상차로 나간다.
    /// 검수에서 색이 틀렸다고 나온 상자는 맞는 색 선반에 자리가 나면 운반 알바가 옮긴다 (M25-3). D 랙은 검수 없음 (들어오면 바로 검수됨).
    /// </summary>
    public sealed class ShelfZone : CargoZone, IScanStation
    {
        [SerializeField] Shelf shelf;

        readonly Dictionary<Interactor, float> inspectProgress = new();
        readonly List<Interactor> inspectGone = new();
        readonly Dictionary<Interactor, ScanIndicator> indicators = new(); // 검수하는 사람 머리 위 `검수 중` 게이지 (2026-12-10)
        readonly Stack<ScanIndicator> spareIndicators = new();

        public Shelf Shelf => shelf;

        bool Large => Warehouse.IsLarge(shelf.Item);

        /// <summary>검수 알바가 와서 검수할 만한가 (IScanStation — 스캔 알바와 같은 흐름, M25-2).</summary>
        public bool StaffScanWanted => shelf.Item != null && !Large && shelf.CountUninspected > 0;

        /// <summary>한 선반에 여러 명이 같이 검수한다 → 독점하는 사람 없음.</summary>
        public bool HasScanRoom(Interactor who) => true;

        public override bool HasCargoFor(Interactor who)
        {
            if (shelf.Item == null || !Warehouse.CanHandle(who, shelf.Item)) return false;
            var orders = OrderService.Instance;
            return (orders != null && shelf.CountReady > 0 && orders.GetDemand(shelf.Item) + who.Reserved(this, shelf.Item) > 0) || MovableMisplaced(who) != null;
        }

        /// <summary>맞는 색 선반에 자리가 있어 옮길 수 있는 오분류 상자의 색 (M25-3). 운반 알바 · 플레이어(빈손일 때만 — 상차 상자와 섞이지 않게).</summary>
        Data.ItemDefinition MovableMisplaced(Interactor who)
        {
            if (who.Forklift || (!who.RestrictToTarget && who.Stack != null && who.Stack.Count.CurrentValue > 0)) return null;
            var item = shelf.MisplacedItem;
            return item != null && SharedStorage.ShelfAllowance(item) > 0 ? item : null;
        }

        protected override bool CanReceive(Cargo cargo, Interactor who)
            => cargo.Item == shelf.Item
               && (cargo.Origin == CargoOrigin.Storage // 분류대에서 온 상자 — D도 보라 분류대 → 지게차 (M31-8, 옛 M11-8: 트럭 → 랙 바로)
                   || (cargo.Origin == CargoOrigin.Shelf && !Economy.PartService.OutboundOpen) // 상차 시간이 아니면 꺼낸 상자를 되돌림 (M17-1, GDD 7.6)
                   || (cargo.Origin == CargoOrigin.Shelf && !who.RestrictToTarget && ReferenceEquals(cargo.TakenFrom, shelf))) // 플레이어는 이 선반에서 집은 상자를 되돌려 놓음 (2026-12-02)
               && cargo.State == CargoState.Normal
               && shelf.HasSpace;

        protected override void Receive(Cargo cargo, Interactor who)
        {
            cargo.Origin = CargoOrigin.Shelf;
            if (Large && !cargo.Inspected) cargo.Inspect(); // D 랙은 검수 없음 `임시`
            shelf.Store(cargo);
        }

        /// <summary>
        /// 하나도 못 넣었을 때 (플레이어만, GDD 7.3): 이 색 상자를 들었는데 선반이 꽉 찼으면 '가득', 그 밖의 상자면 '넣을 수 없음'.
        /// 선반에서 꺼낸 상자(상차로 가는 중)는 세지 않는다.
        /// </summary>
        protected override void OnNothingDropped(Interactor who)
        {
            var sameColor = false;
            var other = false;
            foreach (var cargo in who.Stack.Items)
            {
                if (cargo.Origin == CargoOrigin.Shelf) continue;
                if (cargo.Item == shelf.Item && cargo.Origin == CargoOrigin.Storage && cargo.State == CargoState.Normal) sameColor = true;
                else other = true;
            }
            if (!sameColor && !other) return;
            var anchor = shelf.CountLabel != null ? shelf.CountLabel.transform.position : shelf.transform.position;
            if (sameColor) Notice(who, shelf.CountLabel, anchor + Vector3.up * 0.5f, "가득");
            else NoticeCannotDrop(who, anchor + Vector3.up * 0.5f);
        }

        protected override CargoOrigin GiveOrigin => CargoOrigin.Shelf;

        protected override bool TryGive(Interactor who, out Cargo cargo)
        {
            cargo = null;
            if (shelf.Item == null || !Warehouse.CanHandle(who, shelf.Item)) return false;
            var orders = OrderService.Instance;
            var demand = orders != null && orders.GetDemand(shelf.Item) + who.Reserved(this, shelf.Item)
                - CarriedIndex.HeldByPlayer(who, shelf.Item, CargoOrigin.Shelf) - CarriedIndex.HeldByPlayer(who, shelf.Item, CargoOrigin.Loading) > 0; // 플레이어 손 상자도 수요를 채운 것 (2026-12-02)
            if (who.RestrictToTarget || !demand || shelf.CountReady == 0) // 운반 알바는 틀린 색부터, 플레이어는 상차할 것이 없을 때만 (M25-3)
            {
                if (MovableMisplaced(who) is { } item)
                {
                    cargo = shelf.TakeMisplaced(item);
                    if (cargo != null) cargo.Origin = CargoOrigin.Storage; // 맞는 색 선반이 받는다
                }
            }
            if (cargo == null && demand) cargo = shelf.TakeReady(); // 출처는 Shelf 그대로 → 상차 존만 받는다
            return cargo != null;
        }

        protected override void Update()
        {
            base.Update();
            if (shelf.Item == null || Large)
            {
                inspectProgress.Clear();
                ShowIndicators();
                return;
            }
            var config = Core.GameManager.Instance.Database.Logistics;

            // 멈춰 있는 사람마다 따로 게이지 (M25-2). 움직이거나 나가면 0부터
            inspectGone.Clear();
            foreach (var pair in inspectProgress)
            {
                if (!CanInspectBy(pair.Key, config)) inspectGone.Add(pair.Key);
            }
            foreach (var who in inspectGone) inspectProgress.Remove(who);

            var occupants = Occupants;
            for (var i = 0; i < occupants.Count; i++)
            {
                var who = occupants[i];
                if (!CanInspectBy(who, config) || shelf.CountUninspected == 0) continue;
                inspectProgress.TryGetValue(who, out var progress);
                progress += Time.deltaTime / config.InspectSecondsPerBox;
                if (progress >= 1f)
                {
                    if (shelf.InspectNext()) who.NotifyWork(1); // 스트레스 (M27-2)
                    progress = 0f;
                }
                inspectProgress[who] = progress;
            }
            ShowIndicators();
        }

        /// <summary>검수 중인 사람(게이지가 있고 검수할 상자가 남음)마다 `검수 중` 게이지를 띄우고, 그만둔 사람 것은 숨겨 다시 쓴다.</summary>
        void ShowIndicators()
        {
            var working = shelf.Item != null && shelf.CountUninspected > 0;
            inspectGone.Clear();
            foreach (var pair in indicators)
            {
                if (!working || !inspectProgress.ContainsKey(pair.Key)) inspectGone.Add(pair.Key);
            }
            foreach (var who in inspectGone)
            {
                var view = indicators[who];
                indicators.Remove(who);
                if (view == null) continue; // 씬 내릴 때 먼저 지워짐
                view.Show(null, 0f);
                spareIndicators.Push(view);
            }
            if (!working) return;
            foreach (var pair in inspectProgress)
            {
                if (!indicators.TryGetValue(pair.Key, out var view))
                {
                    view = spareIndicators.Count > 0 ? spareIndicators.Pop() : ScanIndicator.Create(transform, Core.GameManager.Instance.Database.Logistics.InspectBubbleText);
                    indicators[pair.Key] = view;
                }
                view.Show(pair.Key, pair.Value);
            }
        }

        bool CanInspectBy(Interactor who, Data.LogisticsConfig config)
        {
            if (who == null || !who.isActiveAndEnabled || !who.AllowScan || who.CurrentZone != this || !who.IsStill || who.StillTime < config.ScanStartDelay) return false;
            return !who.RestrictToTarget || who.Target == this; // 알바 = 검수하러 온 검수 알바만 (AllowScan)
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            inspectProgress.Clear();
            ShowIndicators();
        }
    }
}
