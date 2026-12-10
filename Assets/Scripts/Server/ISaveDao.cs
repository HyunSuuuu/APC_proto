using System.Threading.Tasks;

namespace APC.Server
{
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
    /// 세이브 DAO — 서버 세이브 읽기 · 쓰기 · 지우기만 맡는다 (2026-12-10 IGameServer에서 분리).
    /// 주고받는 것은 GameSave JSON 한 덩어리. 서버 쪽 칼럼으로 나누고 합치는 일은 구현이 한다.
    /// 초기화 · 로그인이 끝난 뒤에만 부른다 (ServerService가 순서를 지킴).
    /// </summary>
    public interface ISaveDao
    {
        /// <summary>내 세이브(JSON 한 덩어리)를 읽는다.</summary>
        Task<SaveLoadResult> LoadSaveAsync();

        /// <summary>내 세이브를 쓴다 (없으면 만든다). sync = 끝날 때까지 메인 스레드를 막는다 — 백그라운드 · 종료 직전 (비동기면 프로세스가 먼저 죽을 수 있음).</summary>
        Task<bool> WriteSaveAsync(string json, bool sync);

        /// <summary>내 세이브를 지운다. 원래 없으면 성공.</summary>
        Task<bool> DeleteSaveAsync();
    }
}
