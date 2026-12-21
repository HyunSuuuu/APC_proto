using System.Collections.Generic;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 메인 랜드마크 자동 분류기 (전체 맵, Full_설계 4장): 입구(`intake`, Scan 더미)에 쌓인 갈색 상자를 사람 없이 초당 `PerSecond`개씩 색별 자리로 보낸다.
    /// 막힌 색은 건너뛴다 (`SharedStorage.SortOne`). 상자는 이 오브젝트 아래에 있어 랜드마크를 옮기면 함께 간다.
    /// </summary>
    public sealed class LandmarkSorter : MonoBehaviour
    {
        [SerializeField, Tooltip("상자를 받는 입구 더미 (Scan)")] SharedStorage intake;
        [SerializeField, Tooltip("초당 분류 수 — 하차 트럭 강화 단계마다 (넘으면 마지막 값) `임시`")] float[] perSecond = { 3f, 5f, 8f };

        static readonly List<LandmarkSorter> Registered = new();

        public static IReadOnlyList<LandmarkSorter> All => Registered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Registered.Clear();

        /// <summary>몸체 한 변의 절반 (m).</summary>
        public const float HalfSize = 6f;

        public SharedStorage Intake => intake;

        SharedStorage[] lines;

        /// <summary>색별 자리 (역이 자동으로 싣는다).</summary>
        public SharedStorage[] Lines => lines ??= System.Array.FindAll(GetComponentsInChildren<SharedStorage>(), s => s.Kind == StorageKind.Sorted);
        public float PerSecond => perSecond[Mathf.Min(Core.GameManager.Instance.Upgrades.UnloadStage, perSecond.Length) - 1];

        float timer;

        void OnEnable() => Registered.Add(this);

        void OnDisable() => Registered.Remove(this);

        void Update()
        {
            var interval = 1f / PerSecond;
            timer = Mathf.Min(timer + Time.deltaTime, interval * 2f); // 쉬는 동안 밀린 만큼 한꺼번에 나오지 않게
            if (timer < interval) return;
            timer -= interval;
            intake.SortOne(); // 한 프레임에 1개
        }
    }
}
