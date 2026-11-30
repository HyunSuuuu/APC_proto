using System.Collections.Generic;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 (M27-1, 콘텐츠 기획 엑셀): 스트레스가 가득 찬 알바가 와서 쉬는 곳. 휴게실 모듈(`Module_Rest`) 안에 있다.
    /// **M31-2 3단계 (2026-11-30)**: 자리 · 쓰레기통은 따로 놓는 오브젝트 — 같은 모듈 안의 `RestSeat`(의자 자리 2 · 자판기 자리 1) · `TrashBinZone`을 그때그때 모은다.
    /// 빈 자리는 회복이 빠른 곳부터 준다 (자판기 먼저). 다 차면 가장 가까운 의자 앞에서 줄 선다.
    /// 쓰레기통이 모두 가득 차면 쓸 수 없다 (`Usable`) — 플레이어가 쓰레기통 앞에 서면 비운다 (`TrashBinZone`).
    /// 휴게실이 하나라도 켜져 있어야 스트레스가 오른다 (`AnyOpen`).
    /// </summary>
    public sealed class RestArea : MonoBehaviour
    {
        static readonly List<RestArea> All = new();
        readonly Dictionary<Transform, StaffWorker> taken = new();
        Transform scope;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        /// <summary>휴게실이 하나라도 있다 (없으면 스트레스가 오르지 않음, M27-2).</summary>
        public static bool AnyOpen => All.Count > 0;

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

        RestSeat[] Seats => scope.GetComponentsInChildren<RestSeat>();
        TrashBinZone[] Bins => scope.GetComponentsInChildren<TrashBinZone>();

        /// <summary>쓰레기통이 없거나 하나라도 가득 차지 않아 쉴 수 있다.</summary>
        public bool Usable
        {
            get
            {
                var bins = Bins;
                if (bins.Length == 0) return true;
                foreach (var bin in bins)
                {
                    if (!bin.Full) return true;
                }
                return false;
            }
        }

        /// <summary>다 쉰 알바가 쓰레기 1개를 버린다 — 가득 차지 않은 첫 쓰레기통에.</summary>
        public void AddTrash()
        {
            foreach (var bin in Bins)
            {
                if (bin.Full) continue;
                bin.TryAdd();
                return;
            }
        }

        /// <summary>가장 가까운 쓸 수 있는 휴게실 (쓰레기통이 가득이면 제외). 없으면 null.</summary>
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

        /// <summary>빈 자리 중 회복이 가장 빠른 곳을 잡는다 (자판기 먼저). 이미 잡은 자리면 그대로. 없으면 null.</summary>
        public Transform TakeSeat(StaffWorker worker)
        {
            Transform best = null;
            var bestRate = 0f;
            foreach (var seat in Seats)
            {
                foreach (var point in seat.Points)
                {
                    if (point == null) continue;
                    if (taken.TryGetValue(point, out var who) && who != null)
                    {
                        if (who == worker) return point;
                        continue;
                    }
                    if (best != null && seat.RecoverPerSecond <= bestRate) continue;
                    best = point;
                    bestRate = seat.RecoverPerSecond;
                }
            }
            if (best != null) taken[best] = worker;
            return best;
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

        /// <summary>줄 서는 자리 = from에서 가장 가까운 의자 · 자판기 자리 앞 (줄마다 조금씩 비켜 섬). 자리가 없으면 휴게실 가운데.</summary>
        public Vector3 QueuePosition(int number, Vector3 from)
        {
            Transform nearest = null;
            var bestDistance = float.MaxValue;
            foreach (var seat in Seats)
            {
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
