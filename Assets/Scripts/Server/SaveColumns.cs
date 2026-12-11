using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace APC.Server
{
    /// <summary>
    /// 서버 세이브 컬럼 규칙 (2026-12-10, BackendSaveDao에서 뺌) — 뒤끝 `Save` 테이블과 Firebase `users/{uid}` 문서가 같은 컬럼을 쓴다.
    /// `version` · `saved_at` + 숫자는 int 컬럼 하나씩(콘솔에서 바로 고침), 목록 덩어리 · `part` · `inventory`는 JSON 글자 컬럼.
    /// GameSave JSON ↔ 컬럼 대응은 <see cref="Map"/> 한 곳. 옛 세이브(`data` 한 칸에 통째)도 읽는다.
    /// </summary>
    public static class SaveColumns
    {
        public const string Version = "version", SavedAt = "saved_at";
        public const string OldColumn = "data"; // 2026-12-09 전 세이브 통째로 — 읽기만

        enum Kind { Json, Int, Text } // Json = JSON 조각을 글자로 · Int = 숫자 · Text = JSON 문자열 값 그대로

        /// <summary>컬럼 ← GameSave JSON 위치 (덩어리, 덩어리 안 키 — null이면 덩어리 통째로). 세이브 필드를 서버 컬럼으로 빼려면 여기 한 줄.</summary>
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

        /// <summary>읽을 컬럼 이름 전부 (version · saved_at · Map · 옛 data).</summary>
        public static IEnumerable<string> AllColumns
        {
            get
            {
                yield return Version;
                yield return SavedAt;
                foreach (var m in Map) yield return m.column;
                yield return OldColumn;
            }
        }

        /// <summary>
        /// 서버 행(컬럼 → 값. 숫자는 int · long · 숫자 글자 아무거나)을 GameSave JSON 한 덩어리로 합친다.
        /// written에는 서버에 있는 값을 쓸 때와 같은 꼴(int · string)로 채운다 (바뀐 것만 보내려고).
        /// `version`이 없는 옛 행이면 `data` 칸을 그대로(없으면 null = 세이브 없음) 돌려주고 written은 비운다 — 다음 저장이 컬럼으로 나눠 씀.
        /// 값이 깨져 있으면 예외.
        /// </summary>
        public static string Merge(IReadOnlyDictionary<string, object> row, Dictionary<string, object> written)
        {
            written.Clear();
            if (!row.TryGetValue(Version, out var rawVersion) || rawVersion == null)
                return row.TryGetValue(OldColumn, out var old) ? old?.ToString() : null;

            var version = ToInt(rawVersion);
            var root = new JObject { ["version"] = version };
            written[Version] = version;
            if (row.TryGetValue(SavedAt, out var at) && at != null) root["savedAt"] = (string)(written[SavedAt] = at.ToString());
            foreach (var m in Map)
            {
                if (!row.TryGetValue(m.column, out var raw) || raw == null) continue;
                JToken token = m.kind switch
                {
                    Kind.Json => JToken.Parse(raw.ToString()),
                    Kind.Int => ToInt(raw),
                    _ => raw.ToString(),
                };
                written[m.column] = m.kind == Kind.Int ? (int)token : (object)raw.ToString();
                if (m.key == null) root[m.chunk] = token;
                else ((JObject)(root[m.chunk] ??= new JObject()))[m.key] = token;
            }
            return root.ToString(Formatting.None);
        }

        /// <summary>GameSave JSON → 컬럼 값 (int 또는 string). JSON이 깨져 있으면 예외.</summary>
        public static Dictionary<string, object> Split(string json)
        {
            var root = JObject.Parse(json);
            var values = new Dictionary<string, object>
            {
                [Version] = root["version"]?.Value<int>() ?? 0,
                [SavedAt] = root["savedAt"]?.Value<string>() ?? "",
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
            return values;
        }

        /// <summary>values 중 written과 다른 것만 (rowExists가 false면 전부 — 새 행).</summary>
        public static Dictionary<string, object> Changed(Dictionary<string, object> values, Dictionary<string, object> written, bool rowExists)
        {
            var sent = new Dictionary<string, object>();
            foreach (var (column, value) in values)
            {
                object old = null;
                if (rowExists && written.TryGetValue(column, out old) && Equals(old, value)) continue;
                sent[column] = value;
                if (old is string before && value is string after) LogFirstDiff(column, before, after);
            }
            return sent;
        }

        /// <summary>글자 컬럼이 왜 "바뀜"인지 — 처음 다른 위치 앞뒤를 찍는다 (2026-12-10, objects가 접속마다 다시 가는 원인 찾기).</summary>
        static void LogFirstDiff(string column, string before, string after)
        {
            var i = 0;
            var n = Math.Min(before.Length, after.Length);
            while (i < n && before[i] == after[i]) i++;
            var from = Math.Max(0, i - 40);
            string Cut(string s) => s.Substring(from, Math.Min(s.Length, i + 40) - from);
            Debug.Log($"[Server] {column} 바뀜 @{i} (길이 {before.Length}→{after.Length})\n  서버 …{Cut(before)}…\n  지금 …{Cut(after)}…");
        }

        /// <summary>보낸 컬럼 · 바이트 로그. 바이트 = 값을 JSON으로 쓴 UTF-8 크기 (문자열은 따옴표 · 이스케이프 포함). 전체 = {"컬럼":값,...} 본문 크기 (HTTP 헤더 빼고).</summary>
        public static void LogSent(string kind, Dictionary<string, object> sent, string fullJson)
        {
            var total = Encoding.UTF8.GetByteCount(JsonConvert.SerializeObject(sent));
            var sb = new StringBuilder($"[Server] 세이브 {kind} — 컬럼 {sent.Count}개 · {total:N0}B (세이브 전체 {Encoding.UTF8.GetByteCount(fullJson):N0}B) :");
            foreach (var (column, value) in sent)
                sb.Append(' ').Append(column).Append(' ').Append(Encoding.UTF8.GetByteCount(JsonConvert.SerializeObject(value)).ToString("N0")).Append('B');
            Debug.Log(sb.ToString());
        }

        static int ToInt(object value) => Convert.ToInt32(value is string s ? int.Parse(s, CultureInfo.InvariantCulture) : value, CultureInfo.InvariantCulture);
    }
}
