using System;
using System.Collections.Generic;
using APC.Core;
using APC.Data;
using R3;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 오브젝트 보관함 (M31-3, GDD 19b 2026-11-30): 산 오브젝트 · 배치에서 뺀 오브젝트를 **종류 + 단계별 개수**로 든다. 칸 제한 없음, 판매 · 환불 없음.
    /// 가진 개수 = 보관함 + 부지에 놓인 것(`PlacedObject`). 처음엔 카탈로그 `startCount`만 든다 (갈색 선반 4, M33-3 — 시작 구역에 깔린 것은 '놓인 것').
    /// 게임 중 메모리만 — 세이브(M31-9)는 `Export` · `Import`(JSON)를 쓴다. `GameManager.Objects`.
    /// </summary>
    public sealed class ObjectInventory : IDisposable
    {
        /// <summary>구매를 막는 이유.</summary>
        public enum BuyBlock { None, Unknown, Locked, Max, NoMoney }

        readonly ObjectCatalog catalog;
        readonly Wallet wallet;
        readonly LevelProgress level;
        readonly Dictionary<(string id, int stage), int> counts = new();
        readonly Subject<Unit> changed = new();

        public ObjectInventory(ObjectCatalog catalog, Wallet wallet, LevelProgress level)
        {
            this.catalog = catalog;
            this.wallet = wallet;
            this.level = level;
            foreach (var definition in catalog.Objects)
            {
                if (definition.startCount > 0) counts[(definition.id, 1)] = definition.startCount; // 새 게임 시작 물건 (세이브를 불러오면 Import가 덮음)
            }
        }

        /// <summary>보관함이 바뀔 때 (구매 · 넣기 · 꺼내기 · 불러오기).</summary>
        public Observable<Unit> Changed => changed;

        /// <summary>보관함에 든 그 종류 · 단계 수.</summary>
        public int Count(string id, int stage = 1) => counts.TryGetValue((id, stage), out var n) ? n : 0;

        /// <summary>보관함에 든 그 종류 수 (모든 단계).</summary>
        public int CountAll(string id)
        {
            var n = 0;
            foreach (var pair in counts)
            {
                if (pair.Key.id == id) n += pair.Value;
            }
            return n;
        }

        /// <summary>가진 개수 = 보관함 + 놓인 것 (최대 개수 검사 기준).</summary>
        public int Owned(string id) => CountAll(id) + PlacedObject.CountPlaced(id);

        /// <summary>보관함 줄 (종류 · 단계 · 개수, 0개는 빠짐) — 배치 화면 카드용 (M31-5).</summary>
        public List<(ObjectDefinition definition, int stage, int count)> Entries()
        {
            var list = new List<(ObjectDefinition, int, int)>();
            foreach (var definition in catalog.Objects)
            {
                foreach (var pair in counts)
                {
                    if (pair.Key.id == definition.id && pair.Value > 0) list.Add((definition, pair.Key.stage, pair.Value));
                }
            }
            return list;
        }

        /// <summary>최대 개수 = `limitModule` 종류 모듈 수 × `perModule`, 없으면 `maxCount` (2026-12-14 사용자 — 옛 M46-10 레벨별 `maxPerLevel` 대신).</summary>
        public int MaxOf(ObjectDefinition definition)
            => string.IsNullOrEmpty(definition.limitModule) ? definition.maxCount : definition.perModule * ModuleCount(definition.limitModule);

        /// <summary>그 종류(배치 id 앞부분) 모듈을 몇 개 가졌나 = 산 것(보관함) + 지은 것.</summary>
        public static int ModuleCount(string prefix)
        {
            var grid = SiteGrid.Instance;
            if (grid == null || GameManager.Instance == null) return 0;
            var shop = SiteExpansion.Instance;
            var n = 0;
            foreach (var placement in GameManager.Instance.Database.Site.Modules)
            {
                if (SiteLayout.IsKind(placement.id, prefix) && (shop != null ? shop.Owns(placement.id) : grid.IsUnlocked(placement.id))) n++;
            }
            return n;
        }

        /// <summary>최대 개수에 세는 수 = 같은 `limitGroup` 종류 합 (선반 4색, M46-10). 그룹 없으면 그 종류만.</summary>
        public int OwnedForLimit(ObjectDefinition definition)
        {
            if (string.IsNullOrEmpty(definition.limitGroup)) return Owned(definition.id);
            var n = 0;
            foreach (var other in catalog.Objects)
            {
                if (other.limitGroup == definition.limitGroup) n += Owned(other.id);
            }
            return n;
        }

        /// <summary>지금 살 수 있나 (해금 레벨 · 최대 개수 · 돈).</summary>
        public BuyBlock CanBuy(string id)
        {
            var definition = catalog.Get(id);
            if (definition == null) return BuyBlock.Unknown;
            if (level.Level.CurrentValue < definition.unlockLevel) return BuyBlock.Locked;
            if (OwnedForLimit(definition) >= MaxOf(definition)) return BuyBlock.Max;
            if (wallet.Cash.CurrentValue < definition.price) return BuyBlock.NoMoney;
            return BuyBlock.None;
        }

        /// <summary>산다 → 보관함 +1 (1단계). 막히면 false.</summary>
        public bool Buy(string id)
        {
            if (CanBuy(id) != BuyBlock.None || !wallet.TrySpend(catalog.Get(id).price)) return false;
            Add(id);
            return true;
        }

        /// <summary>보관함에 넣는다 (구매 · 배치에서 뺌 — 선반은 단계 유지).</summary>
        public void Add(string id, int stage = 1)
        {
            counts[(id, stage)] = Count(id, stage) + 1;
            changed.OnNext(Unit.Default);
        }

        /// <summary>보관함에서 하나 꺼낸다 (배치에 놓음). 없으면 false.</summary>
        public bool Take(string id, int stage = 1)
        {
            var n = Count(id, stage);
            if (n <= 0) return false;
            if (n == 1) counts.Remove((id, stage));
            else counts[(id, stage)] = n - 1;
            changed.OnNext(Unit.Default);
            return true;
        }

        [Serializable]
        sealed class Saved
        {
            public List<string> ids = new();
            public List<int> stages = new();
            public List<int> counts = new();
        }

        /// <summary>세이브용 JSON (M31-9).</summary>
        public string Export()
        {
            var saved = new Saved();
            foreach (var pair in counts)
            {
                saved.ids.Add(pair.Key.id);
                saved.stages.Add(pair.Key.stage);
                saved.counts.Add(pair.Value);
            }
            return JsonUtility.ToJson(saved);
        }

        /// <summary>세이브 JSON을 불러와 보관함을 바꾼다. 목록에 없는 id는 버린다.</summary>
        public void Import(string json)
        {
            counts.Clear();
            var saved = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<Saved>(json);
            if (saved != null)
            {
                for (var i = 0; i < saved.ids.Count && i < saved.stages.Count && i < saved.counts.Count; i++)
                {
                    if (catalog.Get(saved.ids[i]) == null || saved.counts[i] <= 0) continue;
                    counts[(saved.ids[i], Mathf.Max(1, saved.stages[i]))] = saved.counts[i];
                }
            }
            changed.OnNext(Unit.Default);
        }

        public void Dispose() => changed.Dispose();
    }
}
