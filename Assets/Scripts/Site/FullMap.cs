using APC.Data;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace APC.Site
{
    /// <summary>
    /// 전체 맵 프로토타입(NewGame 전용, 문서 `Document/Full_설계.md`) 스위치: 씬에 있으면 새 규칙(북 하차 · 남 상차, 자동 분류, 기차)을 켠다.
    /// 씬에 없으면(Game.unity) 모든 게 옛 그대로.
    /// </summary>
    public sealed class FullMap : MonoBehaviour
    {
        public static FullMap Instance { get; private set; }

        [SerializeField] FullMapConfig config;

        public FullMapConfig Config => config;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake() => Instance = this;

        void Start() => UI.MiniMap.Create();

        const int LightRenderer = 1; // Mobile · PC_RPAsset 렌더러 목록의 `*_Renderer_Light` (손그림 외곽선 `SketchOutline` 없음)
        bool lightOn;

        /// <summary>손그림 외곽선을 늘 끈다 — 외곽선 없는 3톤(`APC/PropTone`)이 기준 모습 (2026-12-23 사용자, 옛: 저사양에서만).</summary>
        void LateUpdate()
        {
            if (lightOn || Cameras.CameraRig.Instance == null) return;
            lightOn = true;
            Camera.main.GetUniversalAdditionalCameraData().SetRenderer(LightRenderer);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
