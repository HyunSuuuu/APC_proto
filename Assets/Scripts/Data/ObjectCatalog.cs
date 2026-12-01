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

    /// <summary>오브젝트 한 종류 (M31-1, GDD 19b). 칸 수는 작업 자리(알바 · 플레이어가 서는 곳)를 포함한다.</summary>
    [Serializable]
    public sealed class ObjectDefinition
    {
        [Tooltip("저장 · 보관함 키. 바꾸면 세이브가 깨진다")] public string id;
        public string displayName;
        public ObjectKind kind;
        [Tooltip("1m 칸 수 (x = 가로, y = 앞뒤). 회전 0° 기준, 작업 줄 포함 — 프리팹 원점 = 이 칸의 가운데. 배치 겹침은 작업 줄 뺀 몸체만 본다 (2026-12-01)")] public Vector2Int size = Vector2Int.one;
        [Tooltip("size.y 중 앞(로컬 −z) 몇 줄이 작업 자리인가 — 배치 화면에서 연한 색")] public int workRows;
        [Tooltip("놓을 수 있는 구역. 꾸미기는 All")] public ObjectZone zones = ObjectZone.All;
        [Tooltip("배치에서 뺄 수 없음 (옮기기 · 돌리기는 됨). 빠져 있으면 [적용] 불가")] public bool required;
        [Min(0)] public int price;
        [Min(1)] public int unlockLevel = 1;
        [Tooltip("종류별 최대 개수 (보관함 + 놓인 것)"), Min(1)] public int maxCount = 1;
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
        [SerializeField] List<ObjectDefinition> objects = new();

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
                if (definition.size.x < 1 || definition.size.y < 1 || definition.workRows < 0 || definition.workRows >= definition.size.y)
                    Debug.LogWarning($"[ObjectCatalog] {definition.id}: 크기 {definition.size} · 작업 줄 {definition.workRows}이 맞지 않음 (작업 줄 < 앞뒤 칸)", this);
                if (definition.kind == ObjectKind.Decor && definition.required) Debug.LogWarning($"[ObjectCatalog] {definition.id}: 꾸미기는 필수일 수 없음", this);
            }
        }
    }
}
