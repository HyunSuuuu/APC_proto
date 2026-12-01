using System.Collections.Generic;
using UnityEngine;

namespace APC.Lab
{
    /// <summary>
    /// 프리팹에 구워 둔 라이트맵 (실험, 2026-12-01). 유니티 기본 굽기는 씬에 미리 놓인 정적 물체만 굽지만,
    /// 이 게임은 모듈 · 오브젝트를 실행 중에 만들고 옮긴다 → 프리팹 하나를 따로 구워 텍스처와 렌더러별 위치(scaleOffset)를 여기에 저장하고,
    /// 켜질 때 `LightmapSettings.lightmaps`에 붙여 등록한다. 같은 프리팹을 여러 개 놓아도 텍스처는 한 번만 올라간다.
    /// `sunBaked` = 해(직접광 · 그림자)까지 구운 것 → 실시간 해에서 빼서(라이트 레이어) 두 번 밝아지지 않게 한다. 회전하면 그림자 방향이 틀어지므로 회전이 고정인 것만.
    /// 아니면 하늘빛 · AO · 반사광만 구운 것 → 실시간 해가 그대로 비추므로 회전 · 이동해도 된다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrefabLightmap : MonoBehaviour
    {
        [System.Serializable]
        public struct Entry
        {
            public Renderer renderer;
            public int index;          // colors 안 번호
            public Vector4 scaleOffset; // UV2 → 라이트맵 아틀라스 (xy 배율, zw 오프셋)
        }

        /// <summary>실시간 해가 안 비추게 하는 렌더링 레이어 비트 (해는 비트 0만 비춘다. 7은 WallCutout이 씀).</summary>
        public const uint BakedLayerBit = 1u << 6;

        [SerializeField] Texture2D[] colors = new Texture2D[0];
        [SerializeField] Entry[] entries = new Entry[0];
        [SerializeField, Tooltip("해까지 구움 → 실시간 해에서 뺀다")] bool sunBaked;
        [SerializeField, Tooltip("해까지 구웠을 때 가정한 놓일 회전 (도). 다르면 그림자 방향이 틀어진다")] float bakedYaw;

        static readonly Dictionary<Texture2D, int> registered = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => registered.Clear();

        public bool SunBaked => sunBaked;
        public int EntryCount => entries.Length;

        void OnEnable() => Apply();

        /// <summary>텍스처를 전역 라이트맵 목록에 (없으면) 붙이고 렌더러마다 번호 · 위치를 넣는다.</summary>
        public void Apply()
        {
            if (entries.Length == 0 || colors.Length == 0) return;
            if (sunBaked && Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, bakedYaw)) > 1f)
                Debug.LogWarning($"[PrefabLightmap] {name}: {bakedYaw}°로 구웠는데 {transform.eulerAngles.y:F0}°로 놓임 — 구운 그림자 방향이 틀어진다", this);
            var global = new int[colors.Length];
            var current = LightmapSettings.lightmaps;
            List<LightmapData> grown = null;
            for (var i = 0; i < colors.Length; i++)
            {
                // 씬이 바뀌면 전역 목록이 비므로 번호가 아직 같은 텍스처를 가리키는지 확인
                if (registered.TryGetValue(colors[i], out var g) && g < current.Length && current[g].lightmapColor == colors[i])
                {
                    global[i] = g;
                    continue;
                }
                grown ??= new List<LightmapData>(current);
                global[i] = grown.Count;
                grown.Add(new LightmapData { lightmapColor = colors[i] });
                registered[colors[i]] = global[i];
            }
            if (grown != null)
            {
                LightmapSettings.lightmapsMode = LightmapsMode.NonDirectional;
                LightmapSettings.lightmaps = grown.ToArray();
            }
            foreach (var e in entries)
            {
                if (e.renderer == null) continue;
                e.renderer.lightmapIndex = global[e.index];
                e.renderer.lightmapScaleOffset = e.scaleOffset;
                if (sunBaked) e.renderer.renderingLayerMask = (e.renderer.renderingLayerMask & ~1u) | BakedLayerBit;
            }
        }

        /// <summary>구운 빛을 뗀다 (비교용). 텍스처 등록은 그대로 둔다.</summary>
        public void Remove()
        {
            foreach (var e in entries)
            {
                if (e.renderer == null) continue;
                e.renderer.lightmapIndex = -1;
                if (sunBaked) e.renderer.renderingLayerMask = (e.renderer.renderingLayerMask & ~BakedLayerBit) | 1u;
            }
        }

#if UNITY_EDITOR
        /// <summary>굽기 도구가 결과를 넣는다.</summary>
        public void Set(Texture2D[] lightmaps, Entry[] items, bool baked, float yaw)
        {
            bakedYaw = yaw;
            colors = lightmaps;
            entries = items;
            sunBaked = baked;
        }
#endif
    }
}
