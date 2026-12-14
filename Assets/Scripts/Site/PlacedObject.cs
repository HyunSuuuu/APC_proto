using System.Collections.Generic;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 부지에 놓인 오브젝트 표시 (M31-3, 2026-11-30): 오브젝트 프리팹 뿌리에 붙어 `ObjectCatalog` id를 들고, 켜져 있는 동안 `All`에 등록된다.
    /// 가진 개수 = 보관함 + 놓인 것(`CountPlaced`). 선반이면 강화 단계도 읽는다.
    /// </summary>
    public sealed class PlacedObject : MonoBehaviour
    {
        [SerializeField, Tooltip("ObjectCatalog id")] string id;
        [SerializeField, Tooltip("[오브젝트 배치]에서 못 잡음 — 사장실 왼쪽 · 오른쪽 테이블 (M51-1, GDD 4.3). 다른 물건은 여전히 못 겹침")] bool fixedInPlace;

        static readonly List<PlacedObject> Registered = new();

        public static IReadOnlyList<PlacedObject> All => Registered;

        public string Id => id;

        public bool Fixed => fixedInPlace;

        /// <summary>강화 단계 (선반 · 휴게 물건 M46-8 · 쓰레기통 M50-9, 나머지 1).</summary>
        public int Stage => TryGetComponent<Logistics.Shelf>(out var shelf) ? shelf.Stage : TryGetComponent<Staff.RestSeat>(out var seat) ? seat.Stage
            : GetComponentInChildren<Staff.TrashBinZone>() is { } bin ? bin.Stage : 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Registered.Clear();

        void OnEnable() => Registered.Add(this);

        void OnDisable() => Registered.Remove(this);

        /// <summary>지금 부지에 놓인 그 종류 수.</summary>
        public static int CountPlaced(string id)
        {
            var n = 0;
            foreach (var placed in Registered)
            {
                if (placed.id == id) n++;
            }
            return n;
        }
    }
}
