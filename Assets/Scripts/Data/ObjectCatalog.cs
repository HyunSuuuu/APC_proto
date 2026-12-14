using System;
using System.Collections.Generic;
using UnityEngine;

namespace APC.Data
{
    /// <summary>오브젝트를 놓을 수 있는 구역 (M31-1). 여러 개를 고를 수 있다.</summary>
    [Flags]
    public enum ObjectZone
    {
        None = 0,
        Inbound = 1 << 0,
        Outbound = 1 << 1,
        Scan = 1 << 2,
        Storage = 1 << 3,
        Office = 1 << 4, // 사장실 · 사무실 · 인사 담당실
        Rest = 1 << 5,
        Forklift = 1 << 6,
        Empty = 1 << 7, // 빈 칸 (꾸미기만)
        All = ~0,
    }

    /// <summary>기능 = 업무에 쓰임, 일반 = 꾸미기 (GDD 19b 오브젝트 배치).</summary>
    public enum ObjectKind { Function, Decor }

    /// <summary>오브젝트 한 종류 (M31-1, GDD 19b). 칸 수 = 몸체만 — 작업 자리(상호작용 존, 사방)는 칸에 안 들어간다 (M32-3).</summary>
    [Serializable]
    public sealed class ObjectDefinition
    {
        [Tooltip("저장 · 보관함 키. 바꾸면 세이브가 깨진다")] public string id;
        public string displayName;
        public ObjectKind kind;
        [Tooltip("몸체 1m 칸 수 (x = 가로, y = 앞뒤). 회전 0° 기준 — 프리팹 원점 = 몸체 가운데. 상호작용 존은 칸에 안 들어감 (M32-3)")] public Vector2Int size = Vector2Int.one;
        [Tooltip("놓을 수 있는 구역. 꾸미기는 All")] public ObjectZone zones = ObjectZone.All;
        [Tooltip("배치에서 뺄 수 없음 (옮기기 · 돌리기는 됨). 빠져 있으면 [적용] 불가")] public bool required;
        [Min(0)] public int price;
        [Min(1)] public int unlockLevel = 1;
        [Tooltip("종류별 최대 개수 (보관함 + 놓인 것). limitModule이 있으면 그쪽"), Min(1)] public int maxCount = 1;
        [Tooltip("최대 개수를 이 모듈 종류 수에 맞춤 — 배치 id 앞부분 (Store · Rest · In …, SiteLayout.IsKind). 산 것(보관함) + 지은 것을 센다. 비우면 maxCount (2026-12-14 사용자 — 옛 레벨별 maxPerLevel 대신)")] public string limitModule;
        [Min(0), Tooltip("그 모듈 1개당 최대 개수 `임시`")] public int perModule = 1;
        [Tooltip("같은 이름끼리 최대 개수를 합쳐 셈 (선반 4색 = Shelf, M46-10). 비우면 혼자")] public string limitGroup;
        [Tooltip("새 게임 보관함에 처음 들어 있는 수 (갈색 선반 4 — 시작 보관 구역도 빈 모듈, 2026-12-01 M33-3)"), Min(0)] public int startCount;
        [Tooltip("선반 · 팔레트가 담는 상자 수. 0 = 상자 없음")] public int capacity;
        [Tooltip("선반 색 = 받는 회사 (M30-1). 비우면 색 없음")] public CompanyDefinition company;
        [Tooltip("놓을 프리팹 (M31-2에서 채움)")] public GameObject prefab;
        public Sprite icon;
    }

    /// <summary>
    /// 오브젝트 목록 (M31-1, GameDatabase.Objects). 기능 오브젝트(선반 · 팔레트 · 사무실 · 휴게실) + 꾸미기(M31-6).
    /// 크기 · 가격 · 해금 레벨 · 최대 개수는 `임시` (GDD 18장 77 · 80).
    /// </summary>
    [CreateAssetMenu(menuName = "APC/Data/Object Catalog", fileName = "ObjectCatalog")]
    public sealed class ObjectCatalog : ScriptableObject
    {
        [SerializeField, Tooltip("배치 가능한 물건 목록 — 한 줄 = 물건 하나 (크기 · 가격 · 해금 레벨 · 최대 개수 `임시`)")] List<ObjectDefinition> objects = new();

        public IReadOnlyList<ObjectDefinition> Objects => objects;

        /// <summary>id로 찾는다. 없으면 null.</summary>
        public ObjectDefinition Get(string id)
        {
            foreach (var definition in objects)
            {
                if (definition.id == id) return definition;
            }
            return null;
        }

        void OnValidate()
        {
            var seen = new HashSet<string>();
            foreach (var definition in objects)
            {
                if (string.IsNullOrEmpty(definition.id)) Debug.LogWarning($"[ObjectCatalog] id가 빈 오브젝트: {definition.displayName}", this);
                else if (!seen.Add(definition.id)) Debug.LogWarning($"[ObjectCatalog] id 중복: {definition.id}", this);
                if (definition.size.x < 1 || definition.size.y < 1) Debug.LogWarning($"[ObjectCatalog] {definition.id}: 크기 {definition.size}가 1칸보다 작음", this);
                if (definition.kind == ObjectKind.Decor && definition.required) Debug.LogWarning($"[ObjectCatalog] {definition.id}: 꾸미기는 필수일 수 없음", this);
            }
        }
    }
}
