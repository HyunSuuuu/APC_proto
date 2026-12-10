using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MyCSVSystem.Editor
{
    /// <summary>
    /// CSV 표 편집 창 (2026-12-10). CSV를 엑셀처럼 칸으로 보여주고, 고친 값을 같은 CSV 파일에 저장한다.
    /// CSV가 원본이다: 저장하면 ImportAsset → 기존 후처리(CsvPostprocessor · 행 클래스 생성)가 SO를 갱신한다.
    /// 1행 이름 · 2행 타입은 보기만 (타입을 바꾸면 코드 생성이 바뀌므로 파일에서 직접). `#` 줄은 설명 줄로 회색 표시.
    /// 원래 파일의 BOM · 줄바꿈(LF/CRLF)을 지킨다. 타입에 안 맞는 칸이 있으면 저장하지 않는다.
    /// </summary>
    public sealed class CsvTableEditorWindow : EditorWindow
    {
        const float RowHeaderWidth = 46f;
        const float MinColumnWidth = 60f, MaxColumnWidth = 260f;

        [SerializeField] TextAsset csv;
        [SerializeField] List<Row> rows = new(); // 0 = 이름, 1 = 타입, 2~ = 데이터 · 설명 줄
        [SerializeField] bool bom, crlf;
        [SerializeField] bool quoteStrings; // 원래 파일이 따옴표를 쓰면 문자열 데이터 칸을 늘 감싼다 (diff 줄이려고)
        [SerializeField] float[] widths;
        Vector2 scroll;

        [System.Serializable]
        sealed class Row { public List<string> cells = new(); }

        [MenuItem("Tools/CSV/Table Editor")]
        static void OpenEmpty() => GetWindow<CsvTableEditorWindow>("CSV 표");

        [MenuItem("Assets/CSV 표로 편집", false, 30)]
        static void OpenSelected() => Open((TextAsset)Selection.activeObject);

        [MenuItem("Assets/CSV 표로 편집", true)]
        static bool CanOpenSelected() => Selection.activeObject is TextAsset t && IsCsv(t);

        public static void Open(TextAsset asset)
        {
            var window = GetWindow<CsvTableEditorWindow>("CSV 표");
            if (window.hasUnsavedChanges && !window.AskSaveOrDiscard()) return;
            window.Load(asset);
        }

        static bool IsCsv(TextAsset asset) => asset != null && AssetDatabase.GetAssetPath(asset).EndsWith(".csv", System.StringComparison.OrdinalIgnoreCase);

        void OnEnable() => saveChangesMessage = "CSV 표에 저장하지 않은 수정이 있습니다. 저장할까요?";

        public override void SaveChanges()
        {
            if (Save()) base.SaveChanges();
        }

        bool AskSaveOrDiscard()
        {
            int choice = EditorUtility.DisplayDialogComplex("CSV 표", saveChangesMessage, "저장", "취소", "버리기");
            if (choice == 1) return false;
            if (choice == 0) return Save();
            hasUnsavedChanges = false;
            return true;
        }

        void Load(TextAsset asset)
        {
            csv = asset;
            rows.Clear();
            hasUnsavedChanges = false;
            if (!IsCsv(asset)) return;

            var bytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(asset));
            bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            crlf = text.Contains("\r\n");
            quoteStrings = text.Contains('"');

            var errors = new List<string>();
            foreach (var cells in CSVParser.ParseCSV(text, errors))
                rows.Add(new Row { cells = cells });
            foreach (var e in errors) Debug.LogWarning($"[CSV 표] {asset.name}: {e}");

            int columns = rows.Count > 0 ? rows[0].cells.Count : 0;
            foreach (var r in rows) Pad(r, columns);
            widths = new float[columns];
            for (int c = 0; c < columns; c++)
                widths[c] = Mathf.Clamp(rows.Max(r => r.cells[c].Length) * 8f + 16f, MinColumnWidth, MaxColumnWidth);
        }

        static void Pad(Row row, int columns)
        {
            while (row.cells.Count < columns) row.cells.Add("");
        }

        void OnGUI()
        {
            DrawToolbar();
            if (!IsCsv(csv))
            {
                EditorGUILayout.HelpBox("CSV 파일을 고르세요. (Project 창에서 CSV 오른쪽 클릭 → CSV 표로 편집)", MessageType.Info);
                return;
            }
            if (rows.Count < 2)
            {
                EditorGUILayout.HelpBox("1행(이름)과 2행(타입)이 없습니다.", MessageType.Warning);
                return;
            }

            int invalid = 0;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            DrawFixedRow(rows[0], "이름", EditorStyles.boldLabel);
            DrawFixedRow(rows[1], "타입", EditorStyles.miniLabel);
            int removeAt = -1;
            for (int i = 2; i < rows.Count; i++)
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button(new GUIContent((i + 1).ToString(), "이 행 지우기"), EditorStyles.miniButton, GUILayout.Width(RowHeaderWidth))) removeAt = i;
                bool comment = rows[i].cells[0].TrimStart().StartsWith("#");
                for (int c = 0; c < widths.Length; c++)
                {
                    var value = rows[i].cells[c];
                    bool ok = comment || CSVParser.TryParseValue(rows[1].cells[c], value, out _, out _);
                    if (!ok) invalid++;
                    var old = GUI.color;
                    if (comment) GUI.color = new Color(1f, 1f, 1f, 0.5f);
                    else if (!ok) GUI.color = new Color(1f, 0.5f, 0.5f);
                    var edited = EditorGUILayout.DelayedTextField(value, GUILayout.Width(widths[c]));
                    GUI.color = old;
                    if (edited != value)
                    {
                        rows[i].cells[c] = edited;
                        hasUnsavedChanges = true;
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();

            if (removeAt >= 0 && EditorUtility.DisplayDialog("CSV 표", $"{removeAt + 1}행을 지울까요?", "지우기", "취소"))
            {
                rows.RemoveAt(removeAt);
                hasUnsavedChanges = true;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ 행 추가", GUILayout.Width(100)))
            {
                var row = new Row();
                Pad(row, widths.Length);
                rows.Add(row);
                hasUnsavedChanges = true;
            }
            GUILayout.FlexibleSpace();
            if (invalid > 0) EditorGUILayout.LabelField($"타입에 안 맞는 칸 {invalid}개 (빨간 칸) — 저장 안 됨", EditorStyles.miniBoldLabel);
            EditorGUILayout.EndHorizontal();
        }

        void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            var picked = (TextAsset)EditorGUILayout.ObjectField(csv, typeof(TextAsset), false, GUILayout.Width(260));
            if (picked != csv && (!hasUnsavedChanges || AskSaveOrDiscard())) Load(picked);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(!IsCsv(csv)))
            {
                if (GUILayout.Button("다시 읽기", EditorStyles.toolbarButton) && (!hasUnsavedChanges || EditorUtility.DisplayDialog("CSV 표", "저장하지 않은 수정을 버리고 파일에서 다시 읽을까요?", "다시 읽기", "취소")))
                    Load(csv);
                using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                    if (GUILayout.Button(hasUnsavedChanges ? "저장 *" : "저장", EditorStyles.toolbarButton)) Save();
            }
            EditorGUILayout.EndHorizontal();
        }

        void DrawFixedRow(Row row, string label, GUIStyle style)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, EditorStyles.miniLabel, GUILayout.Width(RowHeaderWidth));
            for (int c = 0; c < widths.Length; c++)
                EditorGUILayout.LabelField(new GUIContent(row.cells[c], row.cells[c]), style, GUILayout.Width(widths[c]));
            EditorGUILayout.EndHorizontal();
        }

        bool Save()
        {
            for (int i = 2; i < rows.Count; i++)
            {
                if (rows[i].cells[0].TrimStart().StartsWith("#")) continue;
                for (int c = 0; c < widths.Length; c++)
                {
                    if (CSVParser.TryParseValue(rows[1].cells[c], rows[i].cells[c], out _, out var error)) continue;
                    EditorUtility.DisplayDialog("CSV 표", $"{i + 1}행 '{rows[0].cells[c]}': {error}\n저장하지 않았습니다.", "확인");
                    return false;
                }
            }

            var path = AssetDatabase.GetAssetPath(csv);
            var types = rows[1].cells;
            bool AlwaysQuote(int row, int col) => quoteStrings && row >= 2 && col < types.Count
                && types[col].Trim().ToLowerInvariant() == "string" && !rows[row].cells[0].TrimStart().StartsWith("#");
            File.WriteAllText(path, Format(rows.Select(r => r.cells), crlf ? "\r\n" : "\n", AlwaysQuote), new UTF8Encoding(bom));
            hasUnsavedChanges = false;
            AssetDatabase.ImportAsset(path); // 후처리가 SO · 행 클래스를 갱신
            return true;
        }

        /// <summary>RFC 4180로 쓴다: 쉼표 · 따옴표 · 줄바꿈 · 앞뒤 공백이 있는 칸(+ alwaysQuote가 true인 빈칸 아닌 칸)만 따옴표로 감싸고 "는 ""로. 끝에 줄바꿈 하나.</summary>
        internal static string Format(IEnumerable<List<string>> table, string newline, System.Func<int, int, bool> alwaysQuote = null)
        {
            var sb = new StringBuilder();
            int r = 0;
            foreach (var cells in table)
            {
                for (int c = 0; c < cells.Count; c++)
                {
                    if (c > 0) sb.Append(',');
                    var v = cells[c] ?? "";
                    bool quote = v.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 || (v.Length > 0 && (v[0] == ' ' || v[^1] == ' '))
                        || (v.Length > 0 && alwaysQuote != null && alwaysQuote(r, c));
                    sb.Append(quote ? "\"" + v.Replace("\"", "\"\"") + "\"" : v);
                }
                sb.Append(newline);
                r++;
            }
            return sb.ToString();
        }

        [MenuItem("Tools/CSV/Table Editor 자가 점검")]
        static void SelfTest()
        {
            var table = new List<List<string>>
            {
                new() { "id", "note", "value" },
                new() { "string", "string", "float" },
                new() { "a", "쉼표, 있음", "1.5" },
                new() { "b", "따옴표 \"x\"", "" },
                new() { "c", "줄\n바꿈", "-2" },
                new() { "d", " 앞뒤 공백 ", "0" },
            };
            foreach (var newline in new[] { "\n", "\r\n" })
            {
                var back = CSVParser.ParseCSV(Format(table, newline));
                bool same = back.Count == table.Count && back.Zip(table, (x, y) => x.SequenceEqual(y)).All(b => b);
                if (!same) { Debug.LogError($"[CSV 표] 자가 점검 실패 (줄바꿈 {(newline == "\n" ? "LF" : "CRLF")}) — 쓰고 다시 읽은 값이 다름"); return; }
            }
            Debug.Log("[CSV 표] 자가 점검 통과 — 쓰기 → 읽기 왕복 같음 (LF · CRLF)");
        }
    }
}
