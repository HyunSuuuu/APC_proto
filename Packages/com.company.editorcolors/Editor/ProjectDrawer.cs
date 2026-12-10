using UnityEditor;
using UnityEngine;

namespace EditorColors
{
    /// <summary>Project 창: ① 폴더 색 · ② 하위 영역 그라데이션 · ⑨ 메모. Alt+클릭으로 설정 창.</summary>
    [InitializeOnLoad]
    static class ProjectDrawer
    {
        static ProjectDrawer()
        {
            EditorApplication.projectWindowItemOnGUI += OnItem;
            EditorColorsSettings.Changed += EditorApplication.RepaintProjectWindow;
        }

        static void OnItem(string guid, Rect rect)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets")) return;
            bool isFolder = AssetDatabase.IsValidFolder(path);
            bool listRow = rect.height <= 20f;
            var e = Event.current;
            var s = EditorColorsSettings.instance;

            if (isFolder && e.type == EventType.MouseDown && e.button == 0 && e.alt && rect.Contains(e.mousePosition))
            {
                FolderPopup.Show(rect, guid);
                e.Use();
                return;
            }

            if (e.type != EventType.Repaint) return;

            if (listRow)
            {
                var owner = AreaOwner(path, s);
                if (owner != null) DrawArea(rect, owner.color);
            }

            var own = isFolder ? s.FindFolder(guid) : null;
            if (own == null) return;

            if (own.hasColor)
            {
                var iconRect = listRow ? new Rect(rect.x, rect.y, rect.height, rect.height) : new Rect(rect.x, rect.y, rect.width, rect.width);
                var tex = EditorGUIUtility.FindTexture(EditorGUIUtility.isProSkin ? "d_Folder Icon" : "Folder Icon");
                if (tex != null) GUI.DrawTexture(iconRect, tex, ScaleMode.ScaleToFit, true, 0, Tint(own.color), 0, 0);
            }

            if (listRow && !string.IsNullOrEmpty(own.memo) && rect.width > 220)
            {
                var style = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, normal = { textColor = Palette.Hex("D4A72C") } };
                var w = Mathf.Min(style.CalcSize(new GUIContent(own.memo)).x, rect.width * 0.45f);
                GUI.Label(new Rect(rect.xMax - w - 4, rect.y, w, rect.height), new GUIContent(own.memo, own.memo), style);
            }
        }

        /// <summary>자기 자신이나 가장 가까운 상위 폴더 중 "영역" 켠 색 폴더. 영역 = 부모 줄 + 그 아래 모든 줄.</summary>
        static EditorColorsSettings.FolderEntry AreaOwner(string path, EditorColorsSettings s)
        {
            for (var p = path; p.Length > 0; p = Parent(p))
            {
                var f = s.FindFolder(AssetDatabase.AssetPathToGUID(p));
                if (f != null && f.hasColor) return f.area ? f : null; // 가까운 색 폴더가 우선, 그 폴더가 영역을 껐으면 없음
            }
            return null;
        }

        static string Parent(string p)
        {
            int i = p.LastIndexOf('/');
            return i < 0 ? "" : p.Substring(0, i);
        }

        static void DrawArea(Rect rect, Color c)
        {
            // shortcut: 줄마다 자기 들여쓰기 위치에서 시작(계단 모양). 창 왼쪽 끝부터 칠하려면 두 칸 보기 여부를 알아야 함
            AreaGradient.Draw(new Rect(rect.x - 2, rect.y, rect.xMax - rect.x + 2, rect.height), c);
        }

        // 기본 폴더 아이콘이 회색이라 곱하면 어두워짐: 조금 밝게 올려서 곱한다
        static Color Tint(Color c) => new Color(Mathf.Min(1, c.r * 1.25f), Mathf.Min(1, c.g * 1.25f), Mathf.Min(1, c.b * 1.25f), 1);

        [MenuItem("Assets/Editor Colors/폴더 색 · 메모...", false, 2000)]
        static void OpenFolderPopup() => FolderPopup.ShowFromMenu(Selection.assetGUIDs[0]);

        [MenuItem("Assets/Editor Colors/폴더 색 · 메모...", true)]
        static bool CanOpenFolderPopup() => Selection.assetGUIDs.Length == 1 && AssetDatabase.IsValidFolder(AssetDatabase.GUIDToAssetPath(Selection.assetGUIDs[0]));

        [MenuItem("Assets/Editor Colors/즐겨찾기 추가 · 해제", false, 2001)]
        static void ToggleFavorite()
        {
            var g = Selection.assetGUIDs[0];
            PersonalPrefs.SetFavorite(g, !PersonalPrefs.IsFavorite(g));
        }

        [MenuItem("Assets/Editor Colors/즐겨찾기 추가 · 해제", true)]
        static bool CanToggleFavorite() => CanOpenFolderPopup();
    }
}
