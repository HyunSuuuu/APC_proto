using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace EditorColors
{
    /// <summary>
    /// ⑩ 즐겨찾기 바. Project 창 맨 위(툴바 바로 아래)에 즐겨찾기 폴더 버튼을 붙인다 (개인 설정).
    /// Project 창은 IMGUI라 영역을 밀어낼 수 없어 rootVisualElement 위에 겹쳐 그린다 → 목록 첫 줄을 가린다.
    /// </summary>
    [InitializeOnLoad]
    static class FavoritesBar
    {
        const string BarName = "editorcolors-favorites";
        static readonly Type BrowserType = typeof(Editor).Assembly.GetType("UnityEditor.ProjectBrowser");
        static double nextScan;

        static FavoritesBar()
        {
            EditorApplication.update += Scan;
            PersonalPrefs.FavoritesChanged += RebuildAll;
            Features.Changed += RebuildAll;
        }

        /// <summary>새로 연 Project 창에도 붙도록 0.5초마다 확인</summary>
        static void Scan()
        {
            if (EditorApplication.timeSinceStartup < nextScan || BrowserType == null) return;
            nextScan = EditorApplication.timeSinceStartup + 0.5;
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll(BrowserType))
                if (w.rootVisualElement.Q(BarName) == null) Build(w);
        }

        static void RebuildAll()
        {
            if (BrowserType == null) return;
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll(BrowserType)) Build(w);
        }

        static void Build(EditorWindow w)
        {
            w.rootVisualElement.Q(BarName)?.RemoveFromHierarchy();
            var favs = PersonalPrefs.Favorites;
            var bar = new Toolbar { name = BarName };
            // 비어 있어도 붙여 둔다 (Scan이 매번 다시 만들지 않게). 끄거나 없으면 숨김
            bar.style.display = Features.On(Feature.Favorites) && favs.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            bar.style.position = Position.Absolute;
            bar.style.left = 0;
            bar.style.right = 0;
            bar.style.top = 21; // Project 창 툴바(+ · 검색) 바로 아래
            bar.style.height = 21;

            foreach (var guid in favs)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path)) continue;
                var b = new ToolbarButton(() => Go(w, path)) { text = "★ " + Path.GetFileName(path), tooltip = path + "\n우클릭: 즐겨찾기 해제" };
                b.style.flexShrink = 1;
                b.style.overflow = Overflow.Hidden;
                b.style.textOverflow = TextOverflow.Ellipsis;
                b.RegisterCallback<ContextClickEvent>(_ => PersonalPrefs.SetFavorite(guid, false));
                bar.Add(b);
            }
            w.rootVisualElement.Add(bar);
        }

        /// <summary>두 칸 보기: 그 폴더 내용 열기. 한 칸 보기: 폴더 선택 · 펼친 트리에서 보여 주기.</summary>
        static void Go(EditorWindow browser, string path)
        {
            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (obj == null) return;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            bool twoColumn = BrowserType.GetField("m_ViewMode", flags)?.GetValue(browser)?.ToString() == "TwoColumns";
            var show = BrowserType.GetMethod("ShowFolderContents", flags);
            if (twoColumn && show != null) show.Invoke(browser, new object[] { obj.GetEntityId(), true });
            else
            {
                Selection.activeObject = obj;
                EditorGUIUtility.PingObject(obj);
            }
            browser.Focus();
        }

        [MenuItem("Assets/Editor Colors/즐겨찾기 추가 · 해제", false, 2001)]
        static void ToggleFavorite()
        {
            var g = Selection.assetGUIDs[0];
            PersonalPrefs.SetFavorite(g, !PersonalPrefs.IsFavorite(g));
        }

        [MenuItem("Assets/Editor Colors/즐겨찾기 추가 · 해제", true)]
        static bool CanToggleFavorite() => Features.On(Feature.Favorites) && Selection.assetGUIDs.Length == 1 && AssetDatabase.IsValidFolder(AssetDatabase.GUIDToAssetPath(Selection.assetGUIDs[0]));
    }
}
