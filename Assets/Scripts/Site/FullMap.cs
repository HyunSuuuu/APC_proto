using APC.Data;
using UnityEngine;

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

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
