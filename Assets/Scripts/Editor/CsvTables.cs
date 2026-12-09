using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 기획 CSV → 행 클래스 자동 생성 + ScriptableObject 동기화 (2026-12-09).
    /// 규칙: `Assets/Data/Tables/{이름}.csv` (UTF-8) — 1행 = 필드 이름, 2행 = 타입(int · long · float · double · bool · string), 3행부터 데이터.
    /// 이름이 `#`로 시작하는 열은 기획 메모로 건너뜀.
    /// 가져오면 `Assets/Scripts/Data/Generated/{이름}Row.cs`를 헤더대로 다시 만들고(타입이 바뀌면 클래스도 바뀜 → 쓰는 코드가 안 맞으면 컴파일 에러),
    /// 컴파일이 끝나면 이름이 같은 SO 에셋(`{이름}.asset`)의 `List&lt;{이름}Row&gt;` 필드를 CSV 값으로 덮어쓴다.
    /// CSV가 없으면 SO 값을 그대로 쓴다. 빌드에는 SO만 들어간다 (런타임 CSV 읽기 없음).
    /// </summary>
    public sealed class CsvTables : AssetPostprocessor
    {
        const string TableFolder = "Assets/Data/Tables/";
        const string CodeFolder = "Assets/Scripts/Data/Generated/";

        static readonly Dictionary<string, Type> Types = new()
        {
            ["int"] = typeof(int), ["long"] = typeof(long), ["float"] = typeof(float),
            ["double"] = typeof(double), ["bool"] = typeof(bool), ["string"] = typeof(string),
        };

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            var codeChanged = false;
            var toSync = new List<string>();
            foreach (var path in imported)
            {
                if (!IsTable(path)) continue;
                if (!TryRead(path, out var rows)) continue;
                if (WriteCode(path, rows)) codeChanged = true;
                else toSync.Add(path);
            }
            if (codeChanged) EditorApplication.delayCall += AssetDatabase.Refresh; // 가져오기 중엔 Refresh 못 함 → 다음 틱. 컴파일 뒤 DidReloadScripts에서 전부 동기화
            else foreach (var path in toSync) Sync(path);
        }

        [DidReloadScripts]
        static void SyncAllAfterCompile()
        {
            if (!AssetDatabase.IsValidFolder(TableFolder.TrimEnd('/'))) return;
            foreach (var guid in AssetDatabase.FindAssets("", new[] { TableFolder.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (IsTable(path)) Sync(path);
            }
        }

        [MenuItem("APC/Data/CSV 표 다시 동기화")]
        static void SyncMenu() => SyncAllAfterCompile();

        static bool IsTable(string path)
            => path.StartsWith(TableFolder, StringComparison.Ordinal) && path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);

        static string TableName(string path) => Path.GetFileNameWithoutExtension(path);

        static bool TryRead(string path, out List<List<string>> rows)
        {
            rows = null;
            try
            {
                var text = File.ReadAllText(path, new UTF8Encoding(false, true));
                rows = Parse(text);
            }
            catch (DecoderFallbackException)
            {
                Debug.LogError($"[CSV] {path}: UTF-8이 아님 — 엑셀에서 'CSV UTF-8(쉼표로 분리)'로 저장");
                return false;
            }
            if (rows.Count < 2)
            {
                Debug.LogError($"[CSV] {path}: 1행(이름) · 2행(타입)이 필요");
                return false;
            }
            for (var c = 0; c < rows[0].Count; c++)
            {
                var name = rows[0][c].Trim();
                if (name.Length == 0 || name.StartsWith("#")) continue;
                var type = c < rows[1].Count ? rows[1][c].Trim() : "";
                if (!Types.ContainsKey(type))
                {
                    Debug.LogError($"[CSV] {path}: '{name}' 열 타입 '{type}'을 모름 — {string.Join(" · ", Types.Keys)}");
                    return false;
                }
            }
            return true;
        }

        /// <summary>RFC 4180: 쉼표 · 큰따옴표로 감싼 칸(안의 쉼표 · 줄바꿈 · "" 허용). 빈 줄은 버림.</summary>
        internal static List<List<string>> Parse(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            var quoted = false;
            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (quoted)
                {
                    if (ch != '"') cell.Append(ch);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { row.Add(cell.ToString()); cell.Clear(); }
                else if (ch == '\n' || ch == '\r')
                {
                    if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(cell.ToString()); cell.Clear();
                    if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                    row = new List<string>();
                }
                else cell.Append(ch);
            }
            row.Add(cell.ToString());
            if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
            return rows;
        }

        /// <summary>헤더로 행 클래스 코드를 만든다. 내용이 같으면 쓰지 않음(컴파일 안 함). 바뀌었으면 true.</summary>
        static bool WriteCode(string path, List<List<string>> rows)
        {
            var name = TableName(path);
            var sb = new StringBuilder();
            sb.Append("// <auto-generated> ").Append(path).Append("에서 만듦 (CsvTables) — 직접 고치지 말 것. 열 · 타입은 CSV 1 · 2행을 고친다.\n");
            sb.Append("using System;\n\nnamespace APC.Data\n{\n    [Serializable]\n    public struct ").Append(name).Append("Row\n    {\n");
            for (var c = 0; c < rows[0].Count; c++)
            {
                var field = rows[0][c].Trim();
                if (field.Length == 0 || field.StartsWith("#")) continue;
                sb.Append("        public ").Append(rows[1][c].Trim()).Append(' ').Append(field).Append(";\n");
            }
            sb.Append("    }\n}\n");
            var code = sb.ToString();

            var file = CodeFolder + name + "Row.cs";
            if (File.Exists(file) && File.ReadAllText(file) == code) return false;
            Directory.CreateDirectory(CodeFolder);
            File.WriteAllText(file, code, new UTF8Encoding(false));
            Debug.Log($"[CSV] {file} 다시 만듦 — 컴파일 뒤 {name}.asset 동기화");
            return true;
        }

        /// <summary>CSV 값을 같은 이름 SO의 List&lt;{이름}Row&gt; 필드에 넣는다. 한 칸이라도 틀리면 아무것도 안 바꿈.</summary>
        static void Sync(string path)
        {
            var name = TableName(path);
            if (!TryRead(path, out var rows)) return;

            var rowType = Type.GetType($"APC.Data.{name}Row, Assembly-CSharp");
            if (rowType == null) { Debug.LogWarning($"[CSV] {name}Row 타입이 아직 없음 — 컴파일 뒤 다시 동기화"); return; }

            ScriptableObject asset = null;
            foreach (var guid in AssetDatabase.FindAssets($"{name} t:ScriptableObject"))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(p) == name) { asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(p); break; }
            }
            if (asset == null) { Debug.LogError($"[CSV] {path}: 이름이 같은 SO 에셋 '{name}.asset'이 없음"); return; }

            var listType = typeof(List<>).MakeGenericType(rowType);
            FieldInfo target = null;
            for (var t = asset.GetType(); t != null && target == null; t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (f.FieldType == listType) { target = f; break; }
            if (target == null) { Debug.LogError($"[CSV] {asset.GetType().Name}에 List<{name}Row> 필드가 없음"); return; }

            var list = (IList)Activator.CreateInstance(listType);
            var errors = new StringBuilder();
            for (var r = 2; r < rows.Count; r++)
            {
                var row = Activator.CreateInstance(rowType); // 구조체는 상자에 담아 채운 뒤 넣는다
                for (var c = 0; c < rows[0].Count; c++)
                {
                    var fieldName = rows[0][c].Trim();
                    if (fieldName.Length == 0 || fieldName.StartsWith("#")) continue;
                    var field = rowType.GetField(fieldName);
                    if (field == null) { errors.Append($"\n  '{fieldName}' 필드 없음 (컴파일 전?)"); continue; }
                    var raw = c < rows[r].Count ? rows[r][c] : "";
                    if (TryConvert(raw, field.FieldType, out var value)) field.SetValue(row, value);
                    else errors.Append($"\n  {r + 1}행 '{fieldName}' = '{raw}' → {field.FieldType.Name} 아님");
                }
                list.Add(row);
            }
            if (errors.Length > 0) { Debug.LogError($"[CSV] {path} 동기화 안 함:{errors}"); return; }

            target.SetValue(asset, list);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            Debug.Log($"[CSV] {name}.asset ← {path} ({list.Count}행)");
        }

        /// <summary>빈 칸 = 기본값(0 · false · ""). 숫자는 InvariantCulture(소수점 '.').</summary>
        internal static bool TryConvert(string raw, Type type, out object value)
        {
            var s = raw.Trim();
            value = null;
            if (type == typeof(string)) { value = raw; return true; }
            if (s.Length == 0) { value = Activator.CreateInstance(type); return true; }
            var inv = CultureInfo.InvariantCulture;
            if (type == typeof(int) && int.TryParse(s, NumberStyles.Integer | NumberStyles.AllowThousands, inv, out var i)) value = i;
            else if (type == typeof(long) && long.TryParse(s, NumberStyles.Integer | NumberStyles.AllowThousands, inv, out var l)) value = l;
            else if (type == typeof(float) && float.TryParse(s, NumberStyles.Float | NumberStyles.AllowThousands, inv, out var f)) value = f;
            else if (type == typeof(double) && double.TryParse(s, NumberStyles.Float | NumberStyles.AllowThousands, inv, out var d)) value = d;
            else if (type == typeof(bool))
            {
                if (s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase)) value = true;
                else if (s == "0" || s.Equals("false", StringComparison.OrdinalIgnoreCase)) value = false;
            }
            return value != null;
        }

        [MenuItem("APC/Data/CSV 파서 자가 점검")]
        static void SelfCheck()
        {
            var rows = Parse("a,b\r\nint,string\r\n1,\"x, \"\"y\"\"\nz\"\r\n\r\n");
            Debug.Assert(rows.Count == 3 && rows[2][0] == "1" && rows[2][1] == "x, \"y\"\nz", "[CSV] 파서: 따옴표 · 줄바꿈");
            Debug.Assert(TryConvert("1,060", typeof(int), out var n) && (int)n == 1060, "[CSV] int 천 단위");
            Debug.Assert(TryConvert("", typeof(float), out var e) && (float)e == 0f, "[CSV] 빈 칸 = 0");
            Debug.Assert(!TryConvert("abc", typeof(int), out _), "[CSV] 잘못된 int 거부");
            Debug.Assert(TryConvert("TRUE", typeof(bool), out var b) && (bool)b, "[CSV] bool");
            Debug.Log("[CSV] 자가 점검 끝 (Assert 실패가 없으면 통과)");
        }
    }
}
