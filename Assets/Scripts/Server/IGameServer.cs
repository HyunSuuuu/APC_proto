using System.Threading.Tasks;

namespace APC.Server
{
    /// <summary>서버 구현 종류. ServerConfig에서 하나를 고른다.</summary>
    public enum ServerProvider
    {
        /// <summary>뒤끝 — 메인</summary>
        Backend = 0,
        /// <summary>Firebase — 서브 (SDK를 넣고 APC_FIREBASE를 정의해야 동작)</summary>
        Firebase = 1,
        /// <summary>자체 서버 — 아직 구현 안 함</summary>
        SelfHosted = 2,
        /// <summary>뒤끝 데이터베이스 (테이블 에디터, 2026-12-08) — 유저 테이블 `save`, 덩어리마다 컬럼. ServerConfig에 DB UUID 필요</summary>
        BackendDatabase = 3,
    }

    /// <summary>세이브 불러오기 결과. Ok인데 Json이 null이면 "서버에 세이브 없음(새 게임)".</summary>
    public readonly struct SaveLoadResult
    {
        public readonly bool Ok;
        public readonly string Json;

        public SaveLoadResult(bool ok, string json)
        {
            Ok = ok;
            Json = json;
        }

        public static SaveLoadResult Failed => new(false, null);
    }

    /// <summary>
    /// 게임 코드가 서버에 접근하는 유일한 통로. 뒤끝 · Firebase · 자체 서버가 이걸 구현한다.
    /// 게임 코드는 SDK(BackEnd · Firebase)를 직접 부르지 않는다. 서버 시각은 다음 단계에서 추가한다.
    /// </summary>
    public interface IGameServer
    {
        ServerProvider Provider { get; }

        /// <summary>SDK 초기화. 성공하면 true. 메인 스레드에서 한 번만 부른다.</summary>
        Task<bool> InitializeAsync();

        /// <summary>로그인 (지금은 게스트 — 기기에 묶인 계정). 성공하면 true.</summary>
        Task<bool> LoginAsync();

        /// <summary>내 세이브(JSON 한 덩어리)를 읽는다.</summary>
        Task<SaveLoadResult> LoadSaveAsync();

        /// <summary>내 세이브를 통째로 덮어쓴다 (없으면 만든다).</summary>
        Task<bool> WriteSaveAsync(string json);

        /// <summary>내 세이브를 지운다. 원래 없으면 성공.</summary>
        Task<bool> DeleteSaveAsync();

        /// <summary>서버 현재 시각 (UTC 유닉스 ms). 기기 시계를 바꿔도 영향 없음 — 오프라인 보상 2번 모드가 쓴다.</summary>
        Task<(bool ok, long unixMs)> GetServerTimeAsync();
    }
}
