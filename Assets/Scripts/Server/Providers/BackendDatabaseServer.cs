using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using BACKND.Database;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace APC.Server
{
    /// <summary>
    /// 뒤끝 데이터베이스 세이브 행 (콘솔 테이블 에디터의 유저 테이블 `save`와 같아야 한다).
    /// json 컬럼은 GameSave가 만든 JSON 문자열을 그대로 넣고 그대로 받는다 (SDK가 Newtonsoft로 다시 직렬화하지 않게 — Vector3 때문).
    /// </summary>
    [Table("save", TableType.UserTable)]
    public sealed class SaveRow : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id")] public int Id { get; set; }
        [Column("version")] public int? Version { get; set; }
        [Column("saved_at")] public string SavedAt { get; set; } // 로컬 · 서버 중 새것 고르기용 (2026-12-09)
        [Column("layout", DatabaseType.Json)] public string Layout { get; set; }
        [Column("objects", DatabaseType.Json)] public string Objects { get; set; }
        [Column("belts", DatabaseType.Json)] public string Belts { get; set; }
        [Column("staff", DatabaseType.Json)] public string Staff { get; set; }
        [Column("progress", DatabaseType.Json)] public string Progress { get; set; }
        [Column("economy", DatabaseType.Json)] public string Economy { get; set; }
    }

    /// <summary>
    /// 뒤끝 데이터베이스 구현 (2026-12-08). 초기화 · 게스트 로그인 · 서버 시각은 BackendServer(Base SDK)를 그대로 쓰고,
    /// 세이브만 DB 유저 테이블 `save`의 내 행 하나에 둔다. GameSave의 JSON 맨 위 키(layout · objects · …)가 같은 이름 컬럼 하나씩.
    /// 쓸 때는 지난번과 달라진 컬럼만 보낸다 (첫 저장은 Insert).
    /// </summary>
    public sealed class BackendDatabaseServer : IGameServer
    {
        static readonly string[] Columns = { "layout", "objects", "belts", "staff", "progress", "economy" };

        readonly BackendServer baseServer = new();
        readonly string databaseUuid;
        Client client;
        int? rowId; // 내 행 id. null = 아직 없음
        readonly Dictionary<string, string> written = new(); // 서버에 있는 컬럼 값 (바뀐 것만 보내려고)
        int? writtenVersion;
        string writtenSavedAt;
        bool writing; // shortcut: 쓰는 중에 온 저장은 건너뛴다 — 다음 저장(파트 · 백그라운드)이 담는다. 저장이 잦아지면 큐로

        public BackendDatabaseServer(string databaseUuid) => this.databaseUuid = databaseUuid;

        public ServerProvider Provider => ServerProvider.BackendDatabase;

        public Task<bool> InitializeAsync() => baseServer.InitializeAsync();

        public async Task<bool> LoginAsync()
        {
            if (!await baseServer.LoginAsync()) return false;
            if (string.IsNullOrEmpty(databaseUuid))
            {
                Debug.LogError("[Server] 뒤끝 DB UUID가 비어 있음 — Resources/ServerConfig의 databaseUuid에 넣을 것");
                return false;
            }
            client = new Client(databaseUuid);
            await client.Initialize(); // 실패해도 예외 없이 로그만 남김 → UserUUID로 확인
            if (client.UserUUID == null)
            {
                Debug.LogError("[Server] 뒤끝 DB 초기화 실패 (위 로그 참고)");
                return false;
            }
            Debug.Log("[Server] 뒤끝 DB 연결");
            return true;
        }

        public async Task<SaveLoadResult> LoadSaveAsync()
        {
            try
            {
                var row = await client.From<SaveRow>().OfCurrentUser().FirstOrDefault();
                written.Clear();
                if (row == null)
                {
                    rowId = null;
                    writtenVersion = null;
                    writtenSavedAt = null;
                    return new SaveLoadResult(true, null); // 세이브 없음
                }
                rowId = row.Id;
                writtenVersion = row.Version;
                writtenSavedAt = row.SavedAt;
                var sb = new StringBuilder("{\"version\":").Append(row.Version ?? 0);
                if (row.SavedAt != null) sb.Append(",\"savedAt\":").Append(JsonConvert.ToString(row.SavedAt));
                foreach (var column in Columns)
                {
                    var value = Get(row, column);
                    written[column] = value;
                    if (value != null) sb.Append(",\"").Append(column).Append("\":").Append(value);
                }
                return new SaveLoadResult(true, sb.Append('}').ToString());
            }
            catch (Exception e)
            {
                Debug.LogError("[Server] 뒤끝 DB 세이브 읽기 실패 — 콘솔에 유저 테이블 'save'와 컬럼(saved_at 포함)이 있는지 확인 : " + e.Message);
                return new SaveLoadResult(false, null);
            }
        }

        public async Task<bool> WriteSaveAsync(string json)
        {
            if (writing) return false;
            writing = true;
            try
            {
                var root = JObject.Parse(json);
                var version = root["version"]?.Value<int>();
                var savedAt = root["savedAt"]?.Value<string>();
                var values = new Dictionary<string, string>();
                foreach (var column in Columns) values[column] = root[column]?.ToString(Formatting.None);

                if (rowId == null)
                {
                    var row = new SaveRow { Version = version, SavedAt = savedAt };
                    foreach (var column in Columns) Set(row, column, values[column]);
                    await client.From<SaveRow>().Insert(row); // 자동 증가 id가 row.Id에 들어온다
                    rowId = row.Id;
                }
                else
                {
                    var id = rowId.Value;
                    var query = client.From<SaveRow>().OfCurrentUser().Where(x => x.Id == id);
                    var changed = 0;
                    if (version != writtenVersion) { query = query.Set(x => x.Version, version); changed++; }
                    if (savedAt != writtenSavedAt) { query = query.Set(x => x.SavedAt, savedAt); changed++; }
                    foreach (var column in Columns)
                    {
                        written.TryGetValue(column, out var old);
                        if (values[column] == old) continue;
                        query = SetColumn(query, column, values[column]);
                        changed++;
                    }
                    if (changed == 0) return true;
                    var result = await query.Update();
                    if (result.AffectedRows == 0) Debug.LogWarning($"[Server] 뒤끝 DB 세이브 행(id {id})이 없음 — 바뀐 컬럼 {changed}개를 못 씀");
                }
                foreach (var column in Columns) written[column] = values[column];
                writtenVersion = version;
                writtenSavedAt = savedAt;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] 뒤끝 DB 세이브 쓰기 실패 : " + e.Message);
                return false;
            }
            finally
            {
                writing = false;
            }
        }

        public async Task<bool> DeleteSaveAsync()
        {
            try
            {
                await client.From<SaveRow>().OfCurrentUser().Delete();
                rowId = null;
                written.Clear();
                writtenVersion = null;
                writtenSavedAt = null;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] 뒤끝 DB 세이브 지우기 실패 : " + e.Message);
                return false;
            }
        }

        public Task<(bool ok, long unixMs)> GetServerTimeAsync() => baseServer.GetServerTimeAsync();

        static string Get(SaveRow row, string column) => column switch
        {
            "layout" => row.Layout,
            "objects" => row.Objects,
            "belts" => row.Belts,
            "staff" => row.Staff,
            "progress" => row.Progress,
            "economy" => row.Economy,
            _ => throw new ArgumentException(column),
        };

        static void Set(SaveRow row, string column, string value)
        {
            switch (column)
            {
                case "layout": row.Layout = value; break;
                case "objects": row.Objects = value; break;
                case "belts": row.Belts = value; break;
                case "staff": row.Staff = value; break;
                case "progress": row.Progress = value; break;
                case "economy": row.Economy = value; break;
                default: throw new ArgumentException(column);
            }
        }

        static QueryBuilder<SaveRow> SetColumn(QueryBuilder<SaveRow> query, string column, string value) => column switch
        {
            "layout" => query.Set(x => x.Layout, value),
            "objects" => query.Set(x => x.Objects, value),
            "belts" => query.Set(x => x.Belts, value),
            "staff" => query.Set(x => x.Staff, value),
            "progress" => query.Set(x => x.Progress, value),
            "economy" => query.Set(x => x.Economy, value),
            _ => throw new ArgumentException(column),
        };
    }
}
