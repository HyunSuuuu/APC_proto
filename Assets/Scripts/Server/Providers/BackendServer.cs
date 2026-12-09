using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using BackEnd;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace APC.Server
{
    /// <summary>
    /// 뒤끝 구현 (메인). 키는 SDK의 TheBackendSettings(Resources)에서 읽는다.
    /// 세이브는 게임 정보 테이블 `Save`(개인 테이블)의 행 하나 — 테이블은 뒤끝 콘솔에서 만들어야 한다.
    /// 2026-12-09: 컬럼을 나눔 — `version` · `saved_at` + 숫자는 int 컬럼 하나씩(콘솔에서 바로 고침), 목록 덩어리 · `part` · `inventory`는 JSON 글자 컬럼.
    /// GameSave JSON ↔ 컬럼 대응은 <see cref="Map"/> 한 곳. 쓸 때는 지난번과 달라진 컬럼만 보낸다. 옛 행(`data` 한 칸)도 읽는다.
    /// 지금은 전부 동기 호출이라 부르는 동안 잠깐 멈춘다 (프로토타입. 나중에 비동기 · SendQueue로).
    /// </summary>
    public sealed class BackendServer : IGameServer
    {
        const string Table = "Save"; // 콘솔 테이블 이름 그대로 (대소문자 구분)
        const string OldColumn = "data"; // 2026-12-09 전 세이브 통째로 — 읽기만

        enum Kind { Json, Int, Text } // Json = JSON 조각을 글자로 · Int = 숫자 · Text = JSON 문자열 값 그대로

        /// <summary>컬럼 ← GameSave JSON 위치 (덩어리, 덩어리 안 키 — null이면 덩어리 통째로). 세이브 필드를 서버에 더하면 여기 한 줄.</summary>
        static readonly (string column, string chunk, string key, Kind kind)[] Map =
        {
            ("layout", "layout", null, Kind.Json),
            ("objects", "objects", null, Kind.Json),
            ("belts", "belts", null, Kind.Json),
            ("staff", "staff", null, Kind.Json),
            ("level", "progress", "level", Kind.Int),
            ("xp", "progress", "xp", Kind.Int),
            ("carry_step", "progress", "carryStep", Kind.Int),
            ("speed_step", "progress", "speedStep", Kind.Int),
            ("truck_step", "progress", "truckStep", Kind.Int),
            ("cash", "economy", "cash", Kind.Int),
            ("pad_paid", "economy", "padPaid", Kind.Int),
            ("part", "economy", "part", Kind.Json),
            ("inventory", "economy", "inventory", Kind.Text),
        };

        string rowInDate; // 내 세이브 행 (Load · Insert에서 알게 됨). null = 아직 없음
        readonly Dictionary<string, object> written = new(); // 서버에 있는 컬럼 값 (바뀐 것만 보내려고)

        public ServerProvider Provider => ServerProvider.Backend;

        public Task<bool> InitializeAsync()
        {
            var bro = Backend.Initialize();
            if (bro.IsSuccess()) Debug.Log("[Server] 뒤끝 초기화 성공 : " + bro);   // 성공 시 statusCode 204
            else Debug.LogError("[Server] 뒤끝 초기화 실패 : " + bro);              // 실패 시 statusCode 400대
            return Task.FromResult(bro.IsSuccess());
        }

        public Task<bool> LoginAsync()
        {
            var bro = Backend.BMember.GuestLogin("APC guest");
            // 콘솔에서 게스트 계정이 지워졌는데 기기에 옛 게스트 정보가 남은 경우(401 bad customId)만 — 지우고 새로 만든다.
            // 다른 401(해시키 · 인증 · 장애)에 지우면 기존 계정과 서버 세이브를 영영 잃으므로 메시지로 좁힌다
            if (!bro.IsSuccess() && bro.GetStatusCode() == "401"
                && (bro.GetMessage() ?? "").IndexOf("customId", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Debug.LogWarning("[Server] 뒤끝 게스트 로그인 실패, 기기 게스트 정보를 지우고 다시 시도 : " + bro);
                Backend.BMember.DeleteGuestInfo();
                bro = Backend.BMember.GuestLogin("APC guest");
            }
            if (bro.IsSuccess()) Debug.Log($"[Server] 뒤끝 게스트 로그인 성공 ({bro.GetStatusCode()}) : {Backend.UserInDate}"); // 200 기존 · 201 새 계정
            else Debug.LogError("[Server] 뒤끝 게스트 로그인 실패 : " + bro);
            return Task.FromResult(bro.IsSuccess());
        }

        public Task<SaveLoadResult> LoadSaveAsync()
        {
            var bro = Backend.PlayerData.GetMyData(Table);
            if (!bro.IsSuccess())
            {
                Debug.LogError($"[Server] 뒤끝 세이브 읽기 실패 — 콘솔에 개인 테이블 '{Table}'이 있는지 확인 : {bro}");
                return Task.FromResult(SaveLoadResult.Failed);
            }
            try
            {
                var rows = bro.FlattenRows();
                if (rows == null || rows.Count == 0)
                {
                    rowInDate = null;
                    return Task.FromResult(new SaveLoadResult(true, null)); // 세이브 없음
                }
                var row = rows[0];
                rowInDate = row["inDate"].ToString();
                written.Clear();
                if (!row.ContainsKey("version")) // 옛 행 (2026-12-09 전): data 한 칸 — 다음 저장이 컬럼으로 나눠 씀
                    return Task.FromResult(new SaveLoadResult(true, row.ContainsKey(OldColumn) ? row[OldColumn].ToString() : null));

                var version = int.Parse(row["version"].ToString(), CultureInfo.InvariantCulture);
                var root = new JObject { ["version"] = version };
                written["version"] = version;
                if (row.ContainsKey("saved_at")) root["savedAt"] = (string)(written["saved_at"] = row["saved_at"].ToString());
                foreach (var m in Map)
                {
                    if (!row.ContainsKey(m.column)) continue;
                    var text = row[m.column].ToString();
                    JToken token = m.kind switch
                    {
                        Kind.Json => JToken.Parse(text),
                        Kind.Int => int.Parse(text, CultureInfo.InvariantCulture),
                        _ => text,
                    };
                    written[m.column] = m.kind == Kind.Int ? (int)token : (object)text;
                    if (m.key == null) root[m.chunk] = token;
                    else ((JObject)(root[m.chunk] ??= new JObject()))[m.key] = token;
                }
                return Task.FromResult(new SaveLoadResult(true, root.ToString(Formatting.None)));
            }
            catch (Exception e)
            {
                Debug.LogError("[Server] 뒤끝 세이브 응답을 읽지 못함 : " + e.Message);
                return Task.FromResult(SaveLoadResult.Failed);
            }
        }

        public Task<bool> WriteSaveAsync(string json)
        {
            JObject root;
            try { root = JObject.Parse(json); }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] 세이브 JSON을 읽지 못함 : " + e.Message);
                return Task.FromResult(false);
            }
            var values = new Dictionary<string, object>
            {
                ["version"] = root["version"]?.Value<int>() ?? 0,
                ["saved_at"] = root["savedAt"]?.Value<string>() ?? "",
            };
            foreach (var m in Map)
            {
                var token = m.key == null ? root[m.chunk] : root[m.chunk]?[m.key];
                if (token == null || token.Type == JTokenType.Null) continue;
                values[m.column] = m.kind switch
                {
                    Kind.Json => (object)token.ToString(Formatting.None),
                    Kind.Int => token.Value<int>(),
                    _ => token.Value<string>(),
                };
            }

            var param = new Param();
            var changed = 0;
            foreach (var (column, value) in values)
            {
                if (rowInDate != null && written.TryGetValue(column, out var old) && Equals(old, value)) continue; // 바뀐 컬럼만
                if (value is int i) param.Add(column, i);
                else param.Add(column, (string)value);
                changed++;
            }
            if (rowInDate != null && changed == 0) return Task.FromResult(true);

            BackendReturnObject bro;
            if (rowInDate == null)
            {
                bro = Backend.PlayerData.InsertData(Table, param);
                if (bro.IsSuccess()) rowInDate = bro.GetInDate();
            }
            else
            {
                bro = Backend.PlayerData.UpdateMyData(Table, rowInDate, param);
            }
            if (!bro.IsSuccess())
            {
                Debug.LogWarning("[Server] 뒤끝 세이브 쓰기 실패 : " + bro);
                return Task.FromResult(false);
            }
            foreach (var (column, value) in values) written[column] = value;
            return Task.FromResult(true);
        }

        public Task<bool> DeleteSaveAsync()
        {
            // 접속 직후 예약 삭제는 Load 전에 오므로 행을 먼저 찾는다 (안 찾으면 지운 셈 치고 옛 세이브가 되살아남)
            if (rowInDate == null && !LoadSaveAsync().Result.Ok) return Task.FromResult(false);
            if (rowInDate == null) return Task.FromResult(true); // 서버에 세이브 없음
            var bro = Backend.PlayerData.DeleteMyData(Table, rowInDate);
            if (bro.IsSuccess()) { rowInDate = null; written.Clear(); }
            else Debug.LogWarning("[Server] 뒤끝 세이브 지우기 실패 : " + bro);
            return Task.FromResult(bro.IsSuccess());
        }

        public Task<(bool ok, long unixMs)> GetServerTimeAsync()
        {
            if (!Backend.IsInitialized) return Task.FromResult((false, 0L));
            var bro = Backend.Utils.GetServerTime(); // {"utcTime":"2026-12-04T01:39:08.174Z"} — ms 단위
            if (bro.IsSuccess())
            {
                try
                {
                    var text = bro.GetReturnValuetoJSON()["utcTime"].ToString();
                    var time = DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                    return Task.FromResult((true, time.ToUnixTimeMilliseconds()));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Server] 뒤끝 서버 시각을 읽지 못함 : " + e.Message);
                    return Task.FromResult((false, 0L));
                }
            }
            Debug.LogWarning("[Server] 뒤끝 서버 시각 받기 실패 : " + bro);
            return Task.FromResult((false, 0L));
        }
    }
}
