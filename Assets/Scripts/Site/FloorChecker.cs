using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 사무실 밖 모듈 바닥을 체크무늬로 (2026-12-15 사용자, Game 씬 — 12-15 Game_duple 실험에서 옮김). 4줄마다 3줄은 `Floor_store` / `Floor_store2` 번갈아, 1줄은 `Floor_store`만.
    /// 줄 · 칸은 월드 1m 격자라 모듈 경계를 넘어 이어진다. 방(FloorArt 꺼짐)과 `Floor_store`가 아닌 타일(연석 · 반칸)은 그대로.
    /// ModuleFloor.Awake가 타일을 합치기 직전에 바꾼다 — 실행 중에만 보인다.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // 씬에 있는 모듈 Awake보다 먼저 훅을 건다
    public sealed class FloorChecker : MonoBehaviour
    {
        [SerializeField, Tooltip("바꿀 원래 타일 메시 (P4 Floor_store)")] Mesh store;
        [SerializeField, Tooltip("체크무늬 칸 메시 (P4 Floor_store2)")] Mesh store2;
        [SerializeField, Tooltip("체크무늬 칸 재질 (M_P4_Bright)")] Material store2Material;

        void Awake() => ModuleFloor.BeforeCombine = Apply;

        void OnDestroy()
        {
            if (ModuleFloor.BeforeCombine == (System.Action<Transform>)Apply) ModuleFloor.BeforeCombine = null;
        }

        void Apply(Transform art)
        {
            if (!art.gameObject.activeSelf) return; // 방은 RoomFloor를 쓴다
            foreach (var filter in art.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh != store || !filter.TryGetComponent<MeshRenderer>(out var renderer)) continue;
                var p = filter.transform.position;
                int col = Mathf.FloorToInt(p.x), row = Mathf.FloorToInt(p.z);
                if (Mod(row, 4) == 3 || Mod(col + row, 2) == 0) continue;
                filter.sharedMesh = store2;
                renderer.sharedMaterial = store2Material;
            }
        }

        static int Mod(int a, int m) => ((a % m) + m) % m;
    }
}
