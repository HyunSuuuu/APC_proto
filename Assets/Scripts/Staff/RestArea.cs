using System.Collections.Generic;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 (M27-1, 콘텐츠 기획 엑셀): 스트레스가 가득 찬 알바가 와서 쉬는 곳. 휴게실 모듈(`Module_Rest`) 안에 있다.
    /// **M31-2 3단계 (2026-11-30)**: 자리 · 쓰레기통은 따로 놓는 오브젝트 — 같은 모듈 안의 `RestSeat`(소파 자리 2 · 자판기 자리 1) · `TrashBinZone`을 그때그때 모은다.
    /// **2026-12-10 쓰레기 개편 (사용자)**: 쉬는 알바 = 자판기에서 뽑기(다 차면 줄) → 빈 소파에 앉거나 휴게실 안을 서성이며 먹음 → 다 쉬면 그 자리 바닥에 쓰레기(`RestTrash`).
    /// 바닥 쓰레기가 `trashCapacity`(30 `임시`)면 휴게실을 쓸 수 없다 (`Usable`). 플레이어가 지나가며 주워 쓰레기통(`TrashBinZone`, 용량 무제한)에 버린다.
    /// 휴게실이 하나라도 켜져 있어야 스트레스가 오른다 (`AnyOpen`).
    /// </summary>
    public sealed class RestArea : MonoBehaviour
    {
        static readonly List<RestArea> All = new();
        readonly Dictionary<Transform, StaffWorker> taken = new();
        readonly List<RestTrash> trash = new();
        Transform scope;

        [SerializeField, Min(1), Tooltip("바닥 쓰레기가 이만큼이면 휴게실을 못 씀 `임시`")] int trashCapacity = 30;
        [SerializeField, Tooltip("바닥 쓰레기 모델 (Prop/Trash)")] GameObject trashModel;
        [SerializeField, Min(0.1f), Tooltip("바닥 쓰레기 크기 배율 (모델이 0.2m라 작음) `임시`")] float trashScale = 2.5f;
        [SerializeField, Min(1f), Tooltip("서성이는 범위 = 휴게실 가운데에서 반경 (m) `임시` — 방 벽 안쪽 면(3.95m) 안 (2026-12-11 4 → 3)")] float wanderRadius = 3f;
        [SerializeField, Min(0f), Tooltip("자판기 앞에서 뽑는 시간 (초) `임시`")] float vendSeconds = 1.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        /// <summary>휴게실이 하나라도 있다 (없으면 스트레스가 오르지 않음, M27-2).</summary>
        public static bool AnyOpen => All.Count > 0;

        public int TrashCount => trash.Count;
        public int TrashCapacity => trashCapacity;
        public float VendSeconds => vendSeconds;

        void Awake()
        {
            var module = GetComponentInParent<Site.SiteModule>();
            scope = module != null ? module.transform : transform; // 오브젝트는 모듈 Content 아래 어디에 놓여도 됨
        }

        void OnEnable() => All.Add(this);

        void OnDisable()
        {
            All.Remove(this);
            taken.Clear();
        }

        void OnDestroy()
        {
            foreach (var piece in trash)
            {
                if (piece != null) Destroy(piece.gameObject);
            }
        }

        RestSeat[] Seats => scope.GetComponentsInChildren<RestSeat>();

        /// <summary>바닥 쓰레기가 가득 차지 않아 쉴 수 있다.</summary>
        public bool Usable => trash.Count < trashCapacity;

        /// <summary>다 쉰 알바가 그 자리 바닥에 쓰레기 1개를 남긴다.</summary>
        public void DropTrash(Vector3 position)
        {
            if (trashModel == null) return;
            trash.Add(RestTrash.Spawn(this, trashModel, position, trashScale));
        }

        internal void Remove(RestTrash piece) => trash.Remove(piece);

        /// <summary>가장 가까운 쓸 수 있는 휴게실 (바닥 쓰레기가 가득이면 제외). 없으면 null.</summary>
        public static RestArea Nearest(Vector3 from)
        {
            RestArea best = null;
            var bestDistance = float.MaxValue;
            foreach (var area in All)
            {
                if (!area.Usable) continue;
                var distance = (area.transform.position - from).sqrMagnitude;
                if (distance >= bestDistance) continue;
                best = area;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>빈 자리를 잡는다 — vending = 자판기만, 아니면 소파만. 이미 잡은 자리면 그대로. 없으면 null.</summary>
        public Transform TakeSeat(StaffWorker worker, bool vending)
        {
            foreach (var seat in Seats)
            {
                if (seat.Vending != vending) continue;
                foreach (var point in seat.Points)
                {
                    if (point == null) continue;
                    if (taken.TryGetValue(point, out var who) && who != null)
                    {
                        if (who == worker) return point;
                        continue;
                    }
                    taken[point] = worker;
                    return point;
                }
            }
            return null;
        }

        public void ReleaseSeat(StaffWorker worker)
        {
            Transform mine = null;
            foreach (var pair in taken)
            {
                if (pair.Value == worker) mine = pair.Key;
            }
            if (mine != null) taken.Remove(mine);
        }

        /// <summary>그 자리의 초당 회복량. 자리 오브젝트가 사라졌으면 0.</summary>
        public static float RecoverRate(Transform point)
        {
            var seat = point != null ? point.GetComponentInParent<RestSeat>() : null;
            return seat != null ? seat.RecoverPerSecond : 0f;
        }

        /// <summary>서성일 곳 후보 (휴게실 가운데 둘레 무작위, 걸을 수 있는지는 알바가 맞춘다).</summary>
        public Vector3 WanderPoint()
        {
            var offset = Random.insideUnitCircle * wanderRadius;
            return scope.position + new Vector3(offset.x, 0f, offset.y);
        }

        /// <summary>줄 서는 자리 = from에서 가장 가까운 자판기 자리 앞 (줄마다 조금씩 비켜 섬). 자리가 없으면 휴게실 가운데.</summary>
        public Vector3 QueuePosition(int number, Vector3 from)
        {
            Transform nearest = null;
            var bestDistance = float.MaxValue;
            foreach (var seat in Seats)
            {
                if (!seat.Vending) continue;
                foreach (var point in seat.Points)
                {
                    if (point == null) continue;
                    var distance = (point.position - from).sqrMagnitude;
                    if (distance >= bestDistance) continue;
                    nearest = point;
                    bestDistance = distance;
                }
            }
            if (nearest == null) return transform.position;
            // 줄은 자리에서 휴게실 가운데 쪽으로 (2026-12-11 사용자 — 휴게실에 벽이 생겨, 옛 '물건 → 자리' 방향이면 줄이 벽 밖 · 부지 밖으로 나가 길이 없었다)
            var away = scope.position - nearest.position;
            away.y = 0f;
            var forward = away.sqrMagnitude > 0.01f ? away.normalized : -nearest.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            return nearest.position + forward * (1.2f + 0.7f * (number / 4)) + right * (0.7f * (number % 4 - 1.5f));
        }
    }
}
