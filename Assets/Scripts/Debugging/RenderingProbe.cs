using System.Collections.Generic;
using APC.Logistics;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace APC.Debugging
{
    /// <summary>
    /// 렌더링 원인 가르기 (2026-12-04, `RenderingTest` 씬 전용). 트럭 모드를 Play 시작 전에 정한다 — 트럭이 처음 모델을 만들 때 모드가 적용되므로
    /// 모드를 바꾸려면 Play를 다시 한다. `measure`가 켜져 있으면 `settleSeconds` 뒤 `frames` 프레임을 ProfilerRecorder로 재서 콘솔에 한 줄 남긴다
    /// (Profiler 창 없이 — 창 자체 부하가 안 섞이게). 계획: docs/superpowers/plans/2026-12-04-rendering-test.md
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class RenderingProbe : MonoBehaviour
    {
        [SerializeField, Tooltip("Normal 지금 그대로 · NoRig 문 · 바퀴 안 돌림 + Animator 뺌 · Plain 큐브 1개 · Hidden 그리기만 끔")]
        TruckRig.DebugMode truckMode = TruckRig.DebugMode.Normal;
        [SerializeField] bool measure = true;
        [SerializeField, Min(0f), Tooltip("측정 전 대기 (실제 초)")] float settleSeconds = 30f;
        [SerializeField, Min(10)] int frames = 600;

        const long SpikeNs = 10_000_000; // 10ms

        // D3D12 Present 대기 · 그 안의 GPU 대기 · 목표 프레임(30) 대기
        static readonly string[] WaitMarkers = { "GfxDeviceD3D12.WaitForLastPresentation", "GfxDeviceD3D12.WaitForLastPresentation.WaitForGPU", "WaitForTargetFPS" };
        static readonly string[] WaitLabels = { "present", "presentGpu", "targetFps" };

        ProfilerRecorder batches, setPass, verts, mainThread;
        readonly ProfilerRecorder[] waits = new ProfilerRecorder[3];
        readonly double[] waitSum = new double[3];
        readonly long[] waitMax = new long[3];
        readonly int[] waitSpikes = new int[3];
        readonly FrameTiming[] timing = new FrameTiming[1];
        double sumBatches, sumSetPass, sumVerts, sumMain, sumGpu;
        long maxMain;
        int count, gpuCount;
        float startTime;

        /// <summary>마지막 측정 결과 한 줄 (측정 전이면 null).</summary>
        public static string LastResult { get; private set; }

        void Awake()
        {
            TruckRig.DebugView = truckMode;
            LastResult = null;
            startTime = Time.realtimeSinceStartup;
        }

        void OnEnable()
        {
            if (!measure) return;
            batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            verts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (var h in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(h);
                var i = System.Array.IndexOf(WaitMarkers, d.Name);
                if (i >= 0 && !waits[i].Valid) waits[i] = ProfilerRecorder.StartNew(d.Category, d.Name);
            }
        }

        void OnDisable()
        {
            batches.Dispose(); setPass.Dispose(); verts.Dispose(); mainThread.Dispose();
            for (var i = 0; i < waits.Length; i++) waits[i].Dispose();
        }

        void OnDestroy() => TruckRig.DebugView = TruckRig.DebugMode.Normal; // 도메인 리로드 꺼져 있어도 다른 씬에 안 남게

        void Update()
        {
            if (!measure || count >= frames || Time.realtimeSinceStartup - startTime < settleSeconds) return;
            sumBatches += batches.LastValue;
            sumSetPass += setPass.LastValue;
            sumVerts += verts.LastValue;
            sumMain += mainThread.LastValue;
            if (mainThread.LastValue > maxMain) maxMain = mainThread.LastValue;
            for (var i = 0; i < waits.Length; i++)
            {
                if (!waits[i].Valid) continue;
                var v = waits[i].LastValue;
                waitSum[i] += v;
                if (v > SpikeNs) waitSpikes[i]++;
                if (v > waitMax[i]) waitMax[i] = v;
            }
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0) { sumGpu += timing[0].gpuFrameTime; gpuCount++; }
            if (++count == frames) Report();
        }

        void Report()
        {
            var trucks = 0;
            foreach (var rig in FindObjectsByType<TruckRig>(FindObjectsSortMode.None))
                foreach (var r in rig.GetComponentsInChildren<Renderer>())
                    if (r.isVisible && !r.forceRenderingOff) { trucks++; break; }
            var n = (double)count;
            LastResult = $"[RenderingProbe] mode={truckMode} frames={count} trucksVisible={trucks} batches={sumBatches / n:F0} setPass={sumSetPass / n:F0} verts={sumVerts / n:F0} " +
                         $"mainMs={sumMain / n / 1e6:F2} mainMaxMs={maxMain / 1e6:F1} gpuMs={(gpuCount > 0 ? (sumGpu / gpuCount).ToString("F2") : "n/a")}";
            for (var i = 0; i < waits.Length; i++)
                LastResult += waits[i].Valid
                    ? $" {WaitLabels[i]}: avg={waitSum[i] / n / 1e6:F2} max={waitMax[i] / 1e6:F1} >10ms={waitSpikes[i]}"
                    : $" {WaitLabels[i]}: n/a";
            Debug.Log(LastResult);
        }
    }
}
