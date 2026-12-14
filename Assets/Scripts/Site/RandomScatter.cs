using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 배경 모듈 장식을 칸마다 다르게 흩는다 (2026-12-14 사용자 — 야외 나무 랜덤 배치).
    /// 같은 프리팹이 칸마다 깔려도 월드 위치로 시드를 잡아 칸마다 다르고, SiteBackground가 다시 깔아도 같은 자리에 나온다.
    /// Awake에서 한 번 — SiteBackground.Place(Instantiate) 직후 같은 프레임 MergeChunks보다 먼저라 합친 메시에도 그대로 들어간다.
    /// </summary>
    public sealed class RandomScatter : MonoBehaviour
    {
        [SerializeField, Tooltip("흩을 자식 (나무)")] Transform[] targets;
        [SerializeField, Min(0f), Tooltip("모듈 중심에서 x · z 범위 (m)")] float range = 4.5f;
        [SerializeField, Min(0f), Tooltip("서로 이만큼(m) 떨어뜨린다")] float minGap = 2.2f;
        [SerializeField, Tooltip("크기 배율 범위")] Vector2 scale = new(0.85f, 1.15f);

        void Awake()
        {
            var p = transform.position;
            var random = new System.Random(Mathf.RoundToInt(p.x * 10f) * 73856093 ^ Mathf.RoundToInt(p.z * 10f) * 19349663);
            float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);
            var placed = new Vector3[targets.Length];
            for (var i = 0; i < targets.Length; i++)
            {
                var at = Vector3.zero;
                for (var attempt = 0; attempt < 12; attempt++) // shortcut: 12번 안에 빈자리를 못 찾으면 마지막 자리 — 나무가 많아지면 격자 배치로
                {
                    at = new Vector3(Range(-range, range), 0f, Range(-range, range));
                    var free = true;
                    for (var j = 0; j < i; j++) if ((placed[j] - at).sqrMagnitude < minGap * minGap) { free = false; break; }
                    if (free) break;
                }
                placed[i] = at;
                targets[i].localPosition = at;
                targets[i].localRotation = Quaternion.Euler(0f, Range(0f, 360f), 0f);
                targets[i].localScale = Vector3.one * Range(scale.x, scale.y);
            }
        }
    }
}
