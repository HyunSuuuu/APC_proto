using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EditorColors
{
    /// <summary>Hierarchy 창: ③ 아이콘 · ④ 씬 전환 · ⑤ 구분선 · ⑥ Play 시작 씬 표시 · ⑦ 컴포넌트 아이콘 · ⑧ 활성 토글</summary>
    [InitializeOnLoad]
    static class HierarchyDrawer
    {
        static readonly Dictionary<int, EditorColorsSettings.IconEntry> iconCache = new Dictionary<int, EditorColorsSettings.IconEntry>();
        static readonly List<Component> comps = new List<Component>();
        static GUIStyle sepStyle, chipStyle;

        static HierarchyDrawer()
        {
            EditorApplication.hierarchyWindowItemOnGUI += OnItem;
            EditorApplication.hierarchyChanged += iconCache.Clear;
            EditorColorsSettings.Changed += () => { iconCache.Clear(); EditorApplication.RepaintHierarchyWindow(); };
        }

        static void OnItem(int id, Rect rect)
        {
            var go = EditorUtility.EntityIdToObject(id) as GameObject;
            if (go == null)
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (scene.handle == id) { SceneRow(scene, rect); return; }
                }
                return;
            }

            if (Features.On(Feature.Separator))
            {
                if (IsSeparator(go)) { SeparatorRow(go, rect); return; }
                SeparatorArea(go, rect);
            }
            if (Features.On(Feature.ObjectIcon)) IconOverride(go, id, rect);
            RightSide(go, rect);
        }

        // ---------- ④ 씬 이름 클릭 → 씬 목록 · ⑥ Play 시작 씬 표시 ----------
        static void SceneRow(Scene scene, Rect rect)
        {
            bool switchOn = Features.On(Feature.SceneSwitch), playOn = Features.On(Feature.PlayStart);
            if (!switchOn && !playOn) return;
            chipStyle ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            var start = PersonalPrefs.PlayStartScene;
            bool on = playOn && !string.IsNullOrEmpty(start) && EditorSceneManager.playModeStartScene != null;
            var text = playOn
                ? new GUIContent("▶ Play: " + (on ? Path.GetFileNameWithoutExtension(start) : "현재 씬"), "Play 시작 씬 — 클릭해서 씬 목록 열기")
                : new GUIContent("씬 ▾", "클릭해서 씬 목록 열기");
            float w = chipStyle.CalcSize(text).x + 12;
            var chip = new Rect(rect.xMax - w - 2, rect.y + 1, w, rect.height - 2);

            var e = Event.current;
            if (e.type == EventType.Repaint)
            {
                var c = on ? Palette.Hex("57AB5A") : new Color(0.66f, 0.66f, 0.66f);
                DrawBorder(chip, c);
                chipStyle.normal.textColor = c;
                chipStyle.Draw(chip, text, false, false, false, false);
            }
            else if (switchOn && e.type == EventType.MouseDown && e.button == 0 && !e.alt && !e.shift && !EditorGUI.actionKey && e.clickCount == 1 && rect.Contains(e.mousePosition))
            {
                ScenePopup.Show(new Rect(rect.x, rect.y, rect.width, rect.height));
                e.Use();
            }
        }

        // ---------- ⑤ 구분선 ----------
        public static bool IsSeparator(GameObject go) => go.name.StartsWith("---");

        static void SeparatorRow(GameObject go, Rect rect)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && e.alt && rect.Contains(e.mousePosition))
            {
                SeparatorPopup.Show(rect, go.name);
                e.Use();
                return;
            }
            if (e.type != EventType.Repaint) return;

            sepStyle ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 11, normal = { textColor = Color.white } };
            var band = new Rect(rect.x, rect.y + 1, rect.width, rect.height - 2);
            EditorGUI.DrawRect(band, EditorColorsSettings.instance.SeparatorColor(go.name));
            if (Selection.Contains(go)) DrawBorder(band, new Color(0.54f, 0.71f, 0.97f));
            sepStyle.Draw(band, go.name, false, false, false, false);
        }

        /// <summary>구분선 오브젝트의 자식(손자 포함) 줄 = 구분선 색 연한 그라데이션. 가장 가까운 구분선이 우선.</summary>
        static void SeparatorArea(GameObject go, Rect rect)
        {
            if (Event.current.type != EventType.Repaint) return;
            int depth = 0;
            for (var t = go.transform.parent; t != null; t = t.parent)
            {
                depth++;
                if (!IsSeparator(t.gameObject)) continue;
                // 구분선 줄의 들여쓰기 위치(= 내 위치 - 깊이 x 14)부터 칠해 영역이 한 덩어리로 보이게
                float x = Mathf.Max(0, rect.x - depth * 14f);
                AreaGradient.Draw(new Rect(x, rect.y, rect.xMax - x, rect.height), EditorColorsSettings.instance.SeparatorColor(t.name), 0.7f);
                return;
            }
        }

        [MenuItem("GameObject/Editor Colors/구분선", false, 0)]
        static void CreateSeparator(MenuCommand cmd)
        {
            var go = new GameObject("--- 구분 ---") { tag = "EditorOnly" }; // EditorOnly = 빌드에서 빠짐
            var parent = (cmd.context as GameObject)?.transform.parent;
            if (cmd.context is GameObject sel)
            {
                go.transform.SetParent(parent, false);
                go.transform.SetSiblingIndex(sel.transform.GetSiblingIndex() + 1);
                SceneManager.MoveGameObjectToScene(go, sel.scene);
            }
            Undo.RegisterCreatedObjectUndo(go, "구분선 만들기");
            Selection.activeGameObject = go;
        }

        // ---------- ③ 아이콘 ----------
        static void IconOverride(GameObject go, int id, Rect rect)
        {
            var iconRect = new Rect(rect.x, rect.y, 16, 16);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && !e.shift && !EditorGUI.actionKey && iconRect.Contains(e.mousePosition))
            {
                IconPopup.Show(rect, go);
                e.Use();
                return;
            }
            if (e.type != EventType.Repaint) return;

            var entry = Lookup(go, id);
            var tex = entry != null ? IconPopup.LoadIcon(entry.icon) : null;
            if (tex == null) return;
            EditorGUI.DrawRect(iconRect, RowBackground(id)); // 원래 아이콘 가리기
            var tint = entry.tint;
            if (!go.activeInHierarchy) tint.a *= 0.5f;
            GUI.DrawTexture(iconRect, tex, ScaleMode.ScaleToFit, true, 0, tint, 0, 0);
        }

        static EditorColorsSettings.IconEntry Lookup(GameObject go, int id)
        {
            if (iconCache.TryGetValue(id, out var cached)) return cached;
            var list = EditorColorsSettings.instance.icons;
            EditorColorsSettings.IconEntry found = null;
            if (list.Count > 0)
            {
                var key = GlobalObjectId.GetGlobalObjectIdSlow(go).ToString();
                found = list.Find(i => i.objectId == key);
            }
            iconCache[id] = found;
            return found;
        }

        static Color RowBackground(int id)
        {
            bool pro = EditorGUIUtility.isProSkin;
            // shortcut: 마우스 올림 · 창 포커스 없음 색은 구분 안 함
            if (Selection.Contains((EntityId)id)) return pro ? new Color(0.17f, 0.36f, 0.53f) : new Color(0.23f, 0.45f, 0.69f);
            return pro ? new Color(0.22f, 0.22f, 0.22f) : new Color(0.78f, 0.78f, 0.78f);
        }

        // ---------- ⑦ 컴포넌트 아이콘 · ⑧ 활성 토글 ----------
        static void RightSide(GameObject go, Rect rect)
        {
            var toggle = new Rect(rect.xMax - 16, rect.y, 16, rect.height);
            if (Features.On(Feature.ActiveToggle))
            {
                EditorGUI.BeginChangeCheck();
                bool active = GUI.Toggle(toggle, go.activeSelf, GUIContent.none);
                if (EditorGUI.EndChangeCheck())
                {
                    var targets = Selection.Contains(go) ? Selection.gameObjects : new[] { go };
                    Undo.RecordObjects(targets, active ? "켜기" : "끄기");
                    foreach (var t in targets) t.SetActive(active);
                }
            }
            else toggle.x = rect.xMax; // 토글 자리 없이 컴포넌트 아이콘을 오른쪽 끝부터

            if (Event.current.type != EventType.Repaint || !Features.On(Feature.ComponentIcons)) return;

            go.GetComponents(comps);
            float x = toggle.x - 2;
            int drawn = 0;
            var old = GUI.color;
            if (!go.activeInHierarchy) GUI.color = new Color(1, 1, 1, 0.4f);
            for (int i = comps.Count - 1; i >= 0 && drawn < 5; i--)
            {
                var c = comps[i];
                if (c == null || c is Transform) continue;
                var tex = AssetPreview.GetMiniThumbnail(c);
                if (tex == null) continue;
                x -= 15;
                GUI.Label(new Rect(x, rect.y + 1, 14, 14), new GUIContent(tex, c.GetType().Name), GUIStyle.none);
                drawn++;
            }
            GUI.color = old;
        }

        static void DrawBorder(Rect r, Color c)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1), c);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 1), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 1, r.height), c);
            EditorGUI.DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), c);
        }
    }
}
