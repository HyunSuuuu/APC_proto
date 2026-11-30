using System.Collections.Generic;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 (M27-1, 콘텐츠 기획 엑셀): 스트레스가 가득 찬 알바가 와서 쉬는 자리들 + 쓰레기통. 휴게실 모듈(`Module_Rest`) 안에 있다.
    /// 자리 = 의자(소파, 자리 2 · 초당 1 회복) · 자판기(자리 1 · 초당 2 회복). 빈 자리는 회복이 빠른 곳부터 준다 (자판기 먼저).
    /// 쓰레기통이 가득 차면 쓸 수 없다 (`Usable`) — 플레이어가 쓰레기통 앞에 서면 비운다 (`TrashBinZone`).
    /// 휴게실이 하나라도 켜져 있어야 스트레스가 오른다 (`AnyOpen`).
    /// </summary>
    public sealed class RestArea : MonoBehaviour
    {
        [System.Serializable]
        public struct Seat
        {
            [Tooltip("앉는(서는) 자리")] public Transform point;
            [Min(0.01f), Tooltip("이 자리에서 초당 줄어드는 스트레스 `임시`")] public float recoverPerSecond;
        }

        [SerializeField] Seat[] seats;
        [SerializeField, Tooltip("자리가 다 찼을 때 줄 서는 곳")] Transform queuePoint;
        [SerializeField] TrashBinZone bin;

        static readonly List<RestArea> All = new();
        StaffWorker[] taken;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        /// <summary>휴게실이 하나라도 있다 (없으면 스트레스가 오르지 않음, M27-2).</summary>
        public static bool AnyOpen => All.Count > 0;

        /// <summary>쓰레기통이 가득 차지 않아 쉴 수 있다.</summary>
        public bool Usable => bin == null || !bin.Full;

        public TrashBinZone Bin => bin;

        void Awake() => taken = new StaffWorker[seats.Length];

        void OnEnable() => All.Add(this);

        void OnDisable()
        {
            All.Remove(this);
            for (var i = 0; i < taken.Length; i++) taken[i] = null;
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

        /// <summary>빈 자리 중 회복이 가장 빠른 곳을 잡는다 (자판기 먼저). 없으면 −1.</summary>
        public int TakeSeat(StaffWorker worker)
        {
            var best = -1;
            for (var i = 0; i < seats.Length; i++)
            {
                if (taken[i] != null && taken[i] != worker) continue;
                if (taken[i] == worker) return i;
                if (best < 0 || seats[i].recoverPerSecond > seats[best].recoverPerSecond) best = i;
            }
            if (best >= 0) taken[best] = worker;
            return best;
        }

        public void ReleaseSeat(StaffWorker worker)
        {
            for (var i = 0; i < taken.Length; i++)
            {
                if (taken[i] == worker) taken[i] = null;
            }
        }

        public Transform SeatPoint(int index) => seats[index].point;
        public float RecoverRate(int index) => seats[index].recoverPerSecond;

        /// <summary>줄 서는 자리 (줄마다 조금씩 비켜 섬).</summary>
        public Vector3 QueuePosition(int number)
        {
            var q = queuePoint != null ? queuePoint : transform;
            return q.position + q.right * (0.7f * (number % 4)) - q.forward * (0.7f * (number / 4));
        }
    }
}
