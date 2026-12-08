using System;
using System.IO;
using System.Threading.Tasks;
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
    /// 뒤끝 게임 정보(Base SDK)는 동기 호출이라 씬이 열리기 전에 끝난다. 뒤끝 DB는 비동기라 세이브는 로컬 먼저 쓰기(WriteSave)로 지킨다. Firebase처럼 진짜 비동기면 GameSave.Start 때 아직 Pending일 수 있다.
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
            ServerProvider.BackendDatabase => new BackendDatabaseServer(ServerConfig.LoadDatabaseUuid()),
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

            // 지난 실행에서 서버에 못 올린 로컬 세이브가 있으면 그게 더 새것 — 그걸 쓰고 올린다
            // shortcut: 기기 하나 = 게스트 계정 하나라고 본다. 다른 기기에서 같은 계정을 쓰게 되면 savedAt 비교로
            var pending = ReadPending();
            if (pending != null)
            {
                LoadedSave = pending;
                Debug.Log($"[Server] 못 올린 로컬 세이브를 씀 ({pending.Length}자) — 서버에 올림");
                _ = WriteSave(pending);
            }
        }

        /// <summary>서버에 아직 못 올린 세이브 (로컬 먼저 쓰기, 2026-12-08). 서버 쓰기가 성공하면 지운다.</summary>
        static string PendingPath => Path.Combine(Application.persistentDataPath, "save_pending.json");

        static string pendingJson; // 로컬 파일에 마지막으로 쓴 것 (서버 성공 응답이 옛 저장 것이면 파일을 지우지 않게)

        static string ReadPending()
        {
            try
            {
                return File.Exists(PendingPath) ? File.ReadAllText(PendingPath) : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] 로컬 세이브 읽기 실패 : " + e.Message);
                return null;
            }
        }

        /// <summary>동기로 쓴다 — 종료 · 백그라운드 직전에도 끝난다. 임시 파일에 쓰고 바꿔 넣어 도중에 꺼져도 깨진 파일이 남지 않게.</summary>
        static void WritePending(string json)
        {
            try
            {
                var tmp = PendingPath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(PendingPath)) File.Replace(tmp, PendingPath, null);
                else File.Move(tmp, PendingPath);
                pendingJson = json;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] 로컬 세이브 쓰기 실패 : " + e.Message);
            }
        }

        static void DeletePending()
        {
            try
            {
                if (File.Exists(PendingPath)) File.Delete(PendingPath);
                pendingJson = null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] 로컬 세이브 지우기 실패 : " + e.Message);
            }
        }

        /// <summary>시작 연결 실패 — 저장을 막고 알린다. 씬의 ServerErrorPopup이 SaveStatus · OnFailed를 보고 팝업을 켠다 (2026-12-04).</summary>
        static void Fail(string reason)
        {
            SaveStatus = SaveStatus.Failed;
            FailReason = reason;
            Debug.LogWarning($"[Server] 서버 연결 실패 — {reason}");
            OnFailed?.Invoke(reason);
        }

        /// <summary>
        /// 세이브를 로컬 파일에 먼저 (동기) 쓰고 서버에 올린다. 서버가 성공하면 로컬 파일을 지운다.
        /// 서버 쓰기가 끝나기 전에 앱이 꺼져도 다음 실행 때 로컬 파일을 올린다. 준비(Ready)가 안 됐으면 쓰지 않는다.
        /// </summary>
        /// 돌려주는 Task = 서버 쓰기까지 끝남 (게임 종료 버튼이 기다린다). 보통은 기다리지 않고 버린다.
        public static async Task WriteSave(string json)
        {
            if (SaveStatus != SaveStatus.Ready || Server == null) return;
            WritePending(json);
            if (!await Server.WriteSaveAsync(json)) return;
            LoadedSave = json;
            if (pendingJson == json) DeletePending(); // 그 사이 더 새 저장이 로컬에 있으면 남겨 둔다
        }

        /// <summary>서버 세이브를 지운다 (디버그 [세이브 지우고 다시 시작]).</summary>
        public static async void DeleteSave()
        {
            if (SaveStatus != SaveStatus.Ready || Server == null) return;
            DeletePending(); // 다음 실행 때 되살아나지 않게 먼저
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
