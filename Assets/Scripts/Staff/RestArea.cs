using System.Collections.Generic;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 (M27-1, 콘텐츠 기획 엑셀): 스트레스가 가득 찬 알바가 와서 쉬는 곳. 휴게실 모듈(`Module_Rest`) 안에 있다.
    /// **M31-2 3단계 (2026-11-30)**: 자리 · 쓰레기통은 따로 놓는 오브젝트 — 같은 모듈 안의 `RestSeat`(소파 자리 2 · 자판기 자리 1) · `TrashBinZone`을 그때그때 모은다.
    /// **M44 (2026-12-10, 규칙 1210)**: 쉬는 알바 = 빈 의자 자리를 먼저 잡고 → 간식(자판기 · 간식 바구니 중 재고 있는 것 무작위)을 하나 꺼낸 뒤 → 자리에 앉아 회복 →
    /// 다 쉬면 **그 자리에** 쓰레기(`RestTrash`, 간식을 먹었을 때만). 쓰레기가 놓인 자리는 못 쓴다 → 최대 = 의자 자리 수, 모두 차면 휴게실 못 씀 (`Usable`).
    /// 자리가 없으면 줄 자리에서 기다리다 일하러 돌아간다 (StaffWorker). 플레이어가 지나가며 주워 쓰레기통(`TrashBinZone`, 용량 무제한)에 버린다.
    /// 휴게실이 하나라도 켜져 있어야 스트레스가 오른다 (`AnyOpen`).
    /// </summary>
    public sealed class RestArea : MonoBehaviour
    {
        static readonly List<RestArea> All = new();
        readonly Dictionary<Transform, StaffWorker> taken = new();
        readonly Dictionary<Transform, RestTrash> trash = new(); // 의자 자리 → 그 자리 쓰레기
        Transform scope;

        [SerializeField, Tooltip("바닥 쓰레기 모델 (Prop/Trash)")] GameObject trashModel;
        [SerializeField, Min(0.1f), Tooltip("바닥 쓰레기 크기 배율 (모델이 0.2m라 작음) `임시`")] float trashScale = 2.5f;
        [SerializeField, Min(0f), Tooltip("간식을 꺼내는 시간 (초) `임시`")] float vendSeconds = 1.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        /// <summary>휴게실이 하나라도 있다 (없으면 스트레스가 오르지 않음, M27-2).</summary>
        public static bool AnyOpen => All.Count > 0;

        public int TrashCount => trash.Count;

        /// <summary>쓰레기 최대 = 의자 자리 수 (M44-5).</summary>
        public int TrashCapacity
        {
            get
            {
                var count = 0;
                foreach (var seat in Seats)
                {
                    if (!seat.Vending) count += seat.Points.Length;
                }
                return count;
            }
        }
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
            foreach (var piece in trash.Values)
            {
                if (piece != null) Destroy(piece.gameObject);
            }
        }

        RestSeat[] Seats => scope.GetComponentsInChildren<RestSeat>();

        /// <summary>쓰레기가 모든 의자 자리를 채우지 않아 쉴 수 있다.</summary>
        public bool Usable => trash.Count < TrashCapacity;

        /// <summary>다 쉰 알바가 앉았던 자리에 쓰레기 1개를 남긴다 — 치울 때까지 그 자리는 못 씀.</summary>
        public void DropTrash(Transform seatPoint)
        {
            if (trashModel == null || seatPoint == null || trash.ContainsKey(seatPoint)) return;
            // 자리 점은 소파 뒤라 쓰레기가 가려졌다 — 소파 기준 앞뒤를 뒤집어 앞(카메라 쪽)에 둔다 (2026-12-10 사용자)
            var at = seatPoint.position;
            var owner = seatPoint.GetComponentInParent<RestSeat>();
            if (owner != null)
            {
                var local = owner.transform.InverseTransformPoint(at);
                local.z = -local.z;
                at = owner.transform.TransformPoint(local);
            }
            trash[seatPoint] = RestTrash.Spawn(this, trashModel, at, trashScale);
        }

        internal void Remove(RestTrash piece)
        {
            Transform key = null;
            foreach (var pair in trash)
            {
                if (pair.Value == piece) key = pair.Key;
            }
            if (key != null) trash.Remove(key);
        }

        // 의자 자리가 비었다 (다른 알바 · 쓰레기 없음). worker가 이미 잡은 자리면 true
        bool Free(Transform point, StaffWorker worker)
            => point != null && !trash.ContainsKey(point) && (!taken.TryGetValue(point, out var who) || who == null || who == worker);

        bool HasFreeSeat(StaffWorker worker)
        {
            foreach (var seat in Seats)
            {
                if (seat.Vending) continue;
                foreach (var point in seat.Points)
                {
                    if (Free(point, worker)) return true;
                }
            }
            return false;
        }

        /// <summary>어느 휴게실이든 빈 의자 자리가 있다 — 기다리다 돌아간 알바가 다시 쉬러 갈 때 (M44-3).</summary>
        public static bool AnyFreeSeat
        {
            get
            {
                foreach (var area in All)
                {
                    if (area.HasFreeSeat(null)) return true;
                }
                return false;
            }
        }

        /// <summary>가장 가까운 휴게실 — 빈 의자 자리가 있는 곳 먼저, 없으면 가장 가까운 곳(앞에서 기다림). 휴게실이 없으면 null.</summary>
        public static RestArea Nearest(Vector3 from)
        {
            RestArea best = null;
            var bestDistance = float.MaxValue;
            var bestFree = false;
            foreach (var area in All)
            {
                var free = area.HasFreeSeat(null);
                if (bestFree && !free) continue;
                var distance = (area.transform.position - from).sqrMagnitude;
                if (free == bestFree && distance >= bestDistance) continue;
                best = area;
                bestDistance = distance;
                bestFree = free;
            }
            return best;
        }

        /// <summary>빈 의자 자리를 잡는다 (쓰레기 있는 자리 제외). 이미 잡은 자리면 그대로. 없으면 null.</summary>
        public Transform TakeSeat(StaffWorker worker)
        {
            foreach (var seat in Seats)
            {
                if (seat.Vending) continue;
                foreach (var point in seat.Points)
                {
                    if (!Free(point, worker)) continue;
                    taken[point] = worker;
                    return point;
                }
            }
            return null;
        }

        /// <summary>재고 있는 간식(자판기 · 간식 바구니) 중 무작위 하나에서 1개를 꺼낸다 → 서는 자리 · 회복 속도. 다 비었으면 null (간식 없이 쉼, M44-4).</summary>
        public Transform TakeSnack(out float recoverPerSecond)
        {
            recoverPerSecond = 0f;
            RestSeat pick = null;
            var count = 0;
            foreach (var seat in Seats)
            {
                if (!seat.Vending || seat.Stock <= 0 || seat.Points.Length == 0 || seat.Points[0] == null) continue;
                if (Random.Range(0, ++count) == 0) pick = seat; // 저수지 뽑기 = 고르게 무작위
            }
            if (pick == null || !pick.TakeOne()) return null;
            recoverPerSecond = pick.RecoverPerSecond;
            return pick.Points[0];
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
            // 앞 = 물건(RestSeat 뿌리)에서 자리 쪽으로 — 의자는 바깥을, 자판기는 기계를 보고 앉아서 자리 forward로는 못 정함
            var away = nearest.position - nearest.GetComponentInParent<RestSeat>().transform.position;
            away.y = 0f;
            var forward = away.sqrMagnitude > 0.01f ? away.normalized : -nearest.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            return nearest.position + forward * (1.2f + 0.7f * (number / 4)) + right * (0.7f * (number % 4 - 1.5f));
        }
    }
}
