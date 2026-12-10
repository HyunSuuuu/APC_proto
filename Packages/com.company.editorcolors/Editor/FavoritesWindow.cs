using System.IO;
using UnityEditor;
using UnityEngine;

namespace EditorColors
{
    /// <summary>⑩ 즐겨찾기 바. Project 창 위에 붙여 두는 작은 창 (개인 설정).</summary>
    public class FavoritesWindow : EditorWindow
    {
        [MenuItem("Window/Editor Colors/즐겨찾기")]
        static void Open()
        {
            var w = GetWindow<FavoritesWindow>("즐겨찾기");
            w.minSize = new Vector2(200, 26);
        }

        void OnEnable() => PersonalPrefs.FavoritesChanged += Repaint;
        void OnDisable() => PersonalPrefs.FavoritesChanged -= Repaint;

        void OnGUI()
        {
            var favs = PersonalPrefs.Favorites;
            if (favs.Count == 0)
            {
                EditorGUILayout.LabelField("폴더 우클릭 → Editor Colors → 즐겨찾기 추가", EditorStyles.miniLabel);
                return;
            }

            float x = 4, y = 4, maxX = position.width - 4;
            foreach (var guid in favs)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path)) continue;
                var label = new GUIContent("★ " + Path.GetFileName(path), path + "\n우클릭: 즐겨찾기 해제");
                float w = EditorStyles.miniButton.CalcSize(label).x + 8;
                if (x + w > maxX && x > 4) { x = 4; y += 22; }
                var r = new Rect(x, y, w, 20);
                x += w + 4;

                var e = Event.current;
                if (e.type == EventType.ContextClick && r.Contains(e.mousePosition))
                {
                    PersonalPrefs.SetFavorite(guid, false);
                    e.Use();
                    GUIUtility.ExitGUI();
                }
                if (GUI.Button(r, label, EditorStyles.miniButton)) Go(path);
            }
        }

        static void Go(string path)
        {
            var obj = AssetDatabase.LoadAssetAtPath<Object>(path);
            EditorUtility.FocusProjectWindow();
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }
    }
}
