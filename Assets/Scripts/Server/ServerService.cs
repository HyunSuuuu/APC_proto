using UnityEngine;

namespace APC.Server
{
    /// <summary>서버 세이브 준비 상태.</summary>
    public enum SaveStatus
    {
        /// <summary>초기화 · 로그인 · 불러오기 중</summary>
        Pending,
        /// <summary>불러옴 (세이브가 없을 수도 있음 — LoadedSave가 null)</summary>
        Ready,
        /// <summary>초기화 · 로그인 · 불러오기 중 하나가 실패 — 이번 실행은 서버에 저장하지 않는다 (서버 세이브를 새 게임으로 덮지 않게)</summary>
        Failed,
    }

    /// <summary>
    /// 서버 연결 싱글톤. 씬에 두지 않는다 — Play 시작 시(씬 로드 전) 스스로 1개 만들고 DontDestroyOnLoad로 유지한다.
    /// ServerConfig에서 고른 구현(뒤끝 · Firebase · 자체 서버)을 만들어 초기화 → 로그인 → 세이브 불러오기까지 한다.
    /// 게임 코드는 SDK를 직접 부르지 않고 여기(WriteSave · DeleteSave · LoadedSave)나 ServerService.Server로만 접근한다.
    /// 뒤끝은 동기 호출이라 씬이 열리기 전에 끝난다. Firebase처럼 진짜 비동기면 GameSave.Start 때 아직 Pending일 수 있다.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class ServerService : MonoBehaviour
    {
        static ServerService instance;

        public static ServerService Instance => instance;

        /// <summary>지금 쓰는 서버 구현. 고른 구현이 없으면 null.</summary>
        public static IGameServer Server { get; private set; }

        /// <summary>초기화가 성공했는지.</summary>
        public static bool IsInitialized { get; private set; }

        /// <summary>로그인했는지.</summary>
        public static bool IsLoggedIn { get; private set; }

        public static SaveStatus SaveStatus { get; private set; }

        /// <summary>서버 세이브 JSON (마지막으로 읽거나 쓴 것). null = 세이브 없음.</summary>
        public static string LoadedSave { get; private set; }

        /// <summary>시작 연결이 실패한 단계 (예: "로그인 실패"). 실패 전에는 null.</summary>
        public static string FailReason { get; private set; }

        /// <summary>시작 연결 실패 알림 (인자 = FailReason). 씬 로드 뒤에 실패하는 경우용 — 보통은 SaveStatus를 직접 본다.</summary>
        public static event System.Action<string> OnFailed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            Server = null;
            IsInitialized = false;
            IsLoggedIn = false;
            SaveStatus = SaveStatus.Pending;
            LoadedSave = null;
            FailReason = null;
            OnFailed = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (instance != null) return;
            var go = new GameObject(nameof(ServerService));
            DontDestroyOnLoad(go);
            go.AddComponent<ServerService>();
        }

        static IGameServer Create(ServerProvider provider) => provider switch
        {
            ServerProvider.Backend => new BackendServer(),
            ServerProvider.Firebase => new FirebaseServer(),
            _ => null, // SelfHosted — 아직 없음
        };

        async void Awake()
        {
            // 씬에 실수로 하나 더 놓였을 때 중복 제거
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;

            var provider = ServerConfig.LoadProvider();
            Server = Create(provider);
            if (Server == null)
            {
                Debug.LogError($"[Server] {provider} 구현이 아직 없다 — ServerConfig에서 다른 서버를 고를 것");
                Fail($"{provider} 서버 구현 없음");
                return;
            }

            IsInitialized = await Server.InitializeAsync();
            if (this == null) return; // 도중에 Play가 멈춤
            if (!IsInitialized)
            {
                Fail("서버 초기화 실패");
                return;
            }
            IsLoggedIn = await Server.LoginAsync();
            if (this == null) return;
            if (!IsLoggedIn)
            {
                Fail("로그인 실패");
                return;
            }

            var result = await Server.LoadSaveAsync();
            if (this == null) return;
            if (!result.Ok)
            {
                Fail("세이브 불러오기 실패");
                return;
            }
            LoadedSave = result.Json;
            SaveStatus = SaveStatus.Ready;
            Debug.Log($"[Server] 세이브 {(result.Json != null ? $"불러옴 ({result.Json.Length}자)" : "없음 — 새 게임")}");
        }

        /// <summary>시작 연결 실패 — 저장을 막고 알린다. 씬의 ServerErrorPopup이 SaveStatus · OnFailed를 보고 팝업을 켠다 (2026-12-04).</summary>
        static void Fail(string reason)
        {
            SaveStatus = SaveStatus.Failed;
            FailReason = reason;
            Debug.LogWarning($"[Server] 서버 연결 실패 — {reason}");
            OnFailed?.Invoke(reason);
        }

        /// <summary>세이브를 서버에 통째로 쓴다. 준비(Ready)가 안 됐으면 쓰지 않는다.</summary>
        public static async void WriteSave(string json)
        {
            if (SaveStatus != SaveStatus.Ready || Server == null) return;
            if (await Server.WriteSaveAsync(json)) LoadedSave = json;
        }

        /// <summary>서버 세이브를 지운다 (디버그 [세이브 지우고 다시 시작]).</summary>
        public static async void DeleteSave()
        {
            if (SaveStatus != SaveStatus.Ready || Server == null) return;
            if (await Server.DeleteSaveAsync())
            {
                LoadedSave = null;
                Debug.Log("[Server] 서버 세이브를 지웠습니다");
            }
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
