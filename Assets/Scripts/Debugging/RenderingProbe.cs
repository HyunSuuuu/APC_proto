using APC.Logistics;
using UnityEngine;

namespace APC.Debugging
{
    /// <summary>
    /// 렌더링 원인 가르기 (2026-12-04, `RenderingTest` 씬 전용). 트럭 모드를 Play 시작 전에 정한다 — 트럭이 처음 모델을 만들 때 모드가 적용되므로
    /// 모드를 바꾸려면 Play를 다시 한다. 계획: docs/superpowers/plans/2026-12-04-rendering-test.md
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class RenderingProbe : MonoBehaviour
    {
        [SerializeField, Tooltip("Normal 지금 그대로 · NoRig 문 · 바퀴 안 돌림 + Animator 뺌 · Plain 큐브 1개 · Hidden 그리기만 끔")]
        TruckRig.DebugMode truckMode = TruckRig.DebugMode.Normal;

        void Awake() => TruckRig.DebugView = truckMode;

        void OnDestroy() => TruckRig.DebugView = TruckRig.DebugMode.Normal; // 도메인 리로드 꺼져 있어도 다른 씬에 안 남게
    }
}
