using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace EditorColors
{
    /// <summary>클릭한 자리 아래에 뜨는 작은 창. 바깥을 누르거나 오른쪽 위 ✕를 누르면 닫힌다.</summary>
    public abstract class DropWindow : EditorWindow
    {
        protected abstract string Title { get; }
        protected abstract void Draw();

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Title, EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("✕", "닫기"), EditorStyles.miniButton, GUILayout.Width(22)))
                {
                    Close();
                    GUIUtility.ExitGUI();
                }
            }
            Draw();
        }

        protected static T Open<T>(Rect guiRect, Vector2 size) where T : DropWindow
        {
            var w = CreateInstance<T>();
            var screen = GUIUtility.GUIToScreenRect(guiRect);
            w.ShowAsDropDown(screen, size);
            return w;
        }

        /// <summary>메뉴처럼 GUI 위치가 없을 때: 포커스된 창 가운데쯤에 띄운다.</summary>
        protected static T OpenNearFocused<T>(Vector2 size) where T : DropWindow
        {
            var w = CreateInstance<T>();
            var host = focusedWindow != null ? focusedWindow.position : new Rect(200, 200, 400, 300);
            w.ShowAsDropDown(new Rect(host.x + 40, host.y + 60, 1, 1), size);
            return w;
        }

        protected static bool Swatch(Rect r, Color c, bool selected, string tooltip)
        {
            EditorGUI.DrawRect(r, selected ? Color.white : new Color(0.23f, 0.23f, 0.23f));
            EditorGUI.DrawRect(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), c);
            return GUI.Button(r, new GUIContent("", tooltip), GUIStyle.none);
        }

        protected static bool Same(Color a, Color b) => ((Vector4)(a - b)).sqrMagnitude < 0.0001f;
    }

    /// <summary>① 폴더 색 · ② 하위 영역 그라데이션 · ⑨ 메모 · ⑩ 즐겨찾기</summary>
    public class FolderPopup : DropWindow
    {
        string guid;

        public static void Show(Rect guiRect, string guid) => Open<FolderPopup>(guiRect, new Vector2(300, 250)).guid = guid;

        public static void ShowFromMenu(string guid) => OpenNearFocused<FolderPopup>(new Vector2(300, 250)).guid = guid;

        protected override string Title => AssetDatabase.GUIDToAssetPath(guid);

        protected override void Draw()
        {
            var s = EditorColorsSettings.instance;
            var e = s.FindFolder(guid);
            bool has = e != null && e.hasColor;

            if (Features.On(Feature.FolderColor)) DrawColor(s, e, has);

            if (Features.On(Feature.FolderMemo))
            {
                EditorGUILayout.Space(4);
                EditorGUI.BeginChangeCheck();
                var memo = EditorGUILayout.TextField("메모", e != null ? e.memo : "");
                if (EditorGUI.EndChangeCheck())
                {
                    s.GetOrAddFolder(guid).memo = memo;
                    s.Commit();
                }
            }

            if (Features.On(Feature.Favorites))
            {
                EditorGUI.BeginChangeCheck();
                bool fav = EditorGUILayout.ToggleLeft("즐겨찾기 (개인 설정)", PersonalPrefs.IsFavorite(guid));
                if (EditorGUI.EndChangeCheck()) PersonalPrefs.SetFavorite(guid, fav);
            }

            EditorGUILayout.LabelField("색 · 메모는 ProjectSettings/EditorColors.asset 에 저장 (팀 공유)", EditorStyles.miniLabel);
        }

        void DrawColor(EditorColorsSettings s, EditorColorsSettings.FolderEntry e, bool has)
        {
            EditorGUILayout.LabelField("폴더 색", EditorStyles.miniLabel);

            var row = GUILayoutUtility.GetRect(280, 64);
            float size = (row.width - 4 * 6) / 5f;
            for (int i = 0; i <= Palette.Folder.Length; i++)
            {
                var r = new Rect(row.x + (i % 5) * (size + 6), row.y + (i / 5) * 32, size, 28);
                if (i == Palette.Folder.Length)
                {
                    if (GUI.Button(r, "없음")) { if (e != null) { e.hasColor = false; s.Commit(); } }
                    continue;
                }
                var (name, color) = Palette.Folder[i];
                if (Swatch(r, color, has && Same(e.color, color), name))
                {
                    var t = s.GetOrAddFolder(guid);
                    t.hasColor = true;
                    t.color = color;
                    s.Commit();
                }
            }

            EditorGUI.BeginChangeCheck();
            var custom = EditorGUILayout.ColorField("직접 지정", has ? e.color : Color.gray);
            if (EditorGUI.EndChangeCheck())
            {
                var t = s.GetOrAddFolder(guid);
                t.hasColor = true;
                t.color = new Color(custom.r, custom.g, custom.b, 1f);
                s.Commit();
            }

            if (!Features.On(Feature.FolderArea)) return;
            using (new EditorGUI.DisabledScope(!has))
            {
                EditorGUI.BeginChangeCheck();
                bool area = EditorGUILayout.ToggleLeft("하위 폴더 영역에 같은 계열 그라데이션 표시", has && e.area);
                if (EditorGUI.EndChangeCheck()) { e.area = area; s.Commit(); }
            }
        }
    }

    /// <summary>⑤ 구분선 색</summary>
    public class SeparatorPopup : DropWindow
    {
        string sepName;

        public static void Show(Rect guiRect, string name) => Open<SeparatorPopup>(guiRect, new Vector2(260, 70)).sepName = name;

        protected override string Title => sepName;

        protected override void Draw()
        {
            var s = EditorColorsSettings.instance;
            var row = GUILayoutUtility.GetRect(240, 28);
            var cur = s.SeparatorColor(sepName);
            float size = (row.width - 6 * 4) / 7f;
            for (int i = 0; i < Palette.Separator.Length; i++)
            {
                var c = Palette.Separator[i];
                if (Swatch(new Rect(row.x + i * (size + 4), row.y, size, 24), c, Same(cur, c), "")) s.SetSeparatorColor(sepName, c);
            }
        }
    }

    /// <summary>③ 오브젝트 아이콘 고르기</summary>
    public class IconPopup : DropWindow
    {
        // "type:" = 타입 아이콘(ObjectContent, 없는 아이콘이어도 로그 없음), "builtin:" = 이름으로 찾는 내장 텍스처
        static readonly string[] IconKeys =
        {
            "type:UnityEngine.GameObject, UnityEngine.CoreModule", "builtin:Prefab Icon", "builtin:cs Script Icon", "builtin:Folder Icon", "builtin:Favorite Icon",
            "type:UnityEngine.Camera, UnityEngine.CoreModule", "type:UnityEngine.Light, UnityEngine.CoreModule", "type:UnityEngine.ReflectionProbe, UnityEngine.CoreModule",
            "type:UnityEngine.Canvas, UnityEngine.UIModule", "type:UnityEngine.UI.Image, UnityEngine.UI", "type:UnityEngine.UI.Button, UnityEngine.UI", "type:UnityEngine.EventSystems.EventSystem, UnityEngine.UI",
            "type:UnityEngine.AudioSource, UnityEngine.AudioModule", "type:UnityEngine.AudioListener, UnityEngine.AudioModule", "type:UnityEngine.Animator, UnityEngine.AnimationModule", "type:UnityEngine.ParticleSystem, UnityEngine.ParticleSystemModule",
            "type:UnityEngine.Rigidbody, UnityEngine.PhysicsModule", "type:UnityEngine.BoxCollider, UnityEngine.PhysicsModule", "type:UnityEngine.CharacterController, UnityEngine.PhysicsModule", "type:UnityEngine.AI.NavMeshAgent, UnityEngine.AIModule",
            "type:UnityEngine.MeshRenderer, UnityEngine.CoreModule", "type:UnityEngine.Terrain, UnityEngine.TerrainModule", "type:UnityEngine.WindZone, UnityEngine.WindModule", "type:UnityEngine.Video.VideoPlayer, UnityEngine.VideoModule",
            "type:UnityEngine.Material, UnityEngine.CoreModule", "type:UnityEngine.Mesh, UnityEngine.CoreModule", "type:UnityEngine.Sprite, UnityEngine.CoreModule", "type:UnityEngine.Shader, UnityEngine.CoreModule",
            "type:UnityEngine.TextAsset, UnityEngine.CoreModule", "type:UnityEngine.AnimationClip, UnityEngine.AnimationModule", "type:UnityEngine.Font, UnityEngine.TextRenderingModule", "type:UnityEditor.SceneAsset, UnityEditor.CoreModule",
        };

        static List<string> available;

        string objectId;
        string objectName;
        Texture2D projectImage;

        public static void Show(Rect guiRect, GameObject go)
        {
            var w = Open<IconPopup>(guiRect, new Vector2(300, 260));
            var gid = GlobalObjectId.GetGlobalObjectIdSlow(go);
            w.objectId = gid.identifierType == 0 || gid.assetGUID.Empty() ? null : gid.ToString(); // 저장 안 한 씬은 ID가 없음
            w.objectName = go.name;
            var e = EditorColorsSettings.instance.icons.Find(i => i.objectId == w.objectId);
            if (e != null && e.icon.StartsWith("guid:")) w.projectImage = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(e.icon.Substring(5)));
        }

        public static Texture LoadIcon(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key.StartsWith("guid:")) return AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(key.Substring(5)));
            if (key.StartsWith("builtin:")) return FindBuiltin(key.Substring(8));
            if (key.StartsWith("type:"))
            {
                var t = System.Type.GetType(key.Substring(5));
                return t != null ? EditorGUIUtility.ObjectContent(null, t).image : null;
            }
            return null;
        }

        static Texture FindBuiltin(string name)
        {
            // FindTexture는 없는 이름이면 null (IconContent처럼 오류 로그를 남기지 않음)
            var dark = EditorGUIUtility.isProSkin ? EditorGUIUtility.FindTexture("d_" + name) : null;
            return dark != null ? dark : EditorGUIUtility.FindTexture(name);
        }

        static List<string> Available => available ??= IconKeys.Where(k => LoadIcon(k) != null).ToList();

        protected override string Title => "아이콘 — " + objectName;

        protected override void Draw()
        {
            var s = EditorColorsSettings.instance;
            if (objectId == null)
            {
                EditorGUILayout.HelpBox("씬을 먼저 저장해야 아이콘을 지정할 수 있습니다.", MessageType.Info);
                return;
            }

            var e = s.icons.Find(i => i.objectId == objectId);
            var tint = e != null ? e.tint : Color.white;

            var keys = Available;
            int cols = 8;
            var grid = GUILayoutUtility.GetRect(280, Mathf.Ceil(keys.Count / (float)cols) * 34);
            float size = (grid.width - (cols - 1) * 4) / cols;
            for (int i = 0; i < keys.Count; i++)
            {
                var r = new Rect(grid.x + (i % cols) * (size + 4), grid.y + (i / cols) * 34, size, 30);
                bool selected = e != null && e.icon == keys[i];
                EditorGUI.DrawRect(r, selected ? new Color(0.54f, 0.71f, 0.97f) : new Color(0.16f, 0.16f, 0.16f));
                EditorGUI.DrawRect(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), new Color(0.2f, 0.2f, 0.2f));
                GUI.DrawTexture(new Rect(r.center.x - 8, r.center.y - 8, 16, 16), LoadIcon(keys[i]), ScaleMode.ScaleToFit, true, 0, tint, 0, 0);
                if (GUI.Button(r, new GUIContent("", Tip(keys[i])), GUIStyle.none)) Set(keys[i], tint);
            }

            EditorGUI.BeginChangeCheck();
            projectImage = (Texture2D)EditorGUILayout.ObjectField("프로젝트 이미지", projectImage, typeof(Texture2D), false);
            if (EditorGUI.EndChangeCheck() && projectImage != null)
                Set("guid:" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(projectImage)), tint);

            using (new EditorGUI.DisabledScope(e == null))
            {
                var row = GUILayoutUtility.GetRect(280, 26);
                GUI.Label(new Rect(row.x, row.y + 4, 60, 18), "아이콘 색", EditorStyles.miniLabel);
                for (int i = 0; i < Palette.IconTint.Length; i++)
                {
                    var c = Palette.IconTint[i];
                    if (Swatch(new Rect(row.x + 62 + i * 26, row.y + 2, 22, 22), c, Same(tint, c), i == 0 ? "원래 색" : "") && e != null) Set(e.icon, c);
                }
            }

            if (GUILayout.Button("기본 아이콘으로"))
            {
                s.icons.RemoveAll(i => i.objectId == objectId);
                s.Commit();
            }
        }

        static string Tip(string key)
        {
            var name = key.Substring(key.IndexOf(':') + 1).Split(',')[0];
            return name.Substring(name.LastIndexOf('.') + 1).Replace(" Icon", "");
        }

        void Set(string icon, Color tint)
        {
            var s = EditorColorsSettings.instance;
            var e = s.icons.Find(i => i.objectId == objectId);
            if (e == null) s.icons.Add(e = new EditorColorsSettings.IconEntry { objectId = objectId });
            e.icon = icon;
            e.tint = tint;
            s.Commit();
        }
    }

    /// <summary>④ 씬 전환 · ⑥ Play 시작 씬 · ⑪ 최근 씬</summary>
    public class ScenePopup : DropWindow
    {
        Vector2 scroll;
        List<string> all;
        static double closedAt;

        // 열린 채 씬 줄을 다시 누르면: 포커스를 잃어 먼저 닫히고 그 클릭이 다시 열려던 것 → 방금 닫혔으면 열지 않는다
        void OnDisable() => closedAt = EditorApplication.timeSinceStartup;

        public static void Show(Rect guiRect)
        {
            if (EditorApplication.timeSinceStartup - closedAt < 0.2) return;
            var w = Open<ScenePopup>(guiRect, new Vector2(Mathf.Max(guiRect.width, 320), 360));
            var build = EditorBuildSettings.scenes.Select(s => s.path);
            var assets = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p);
            w.all = build.Concat(assets).Where(File.Exists).Distinct().ToList();
        }

        protected override string Title => "씬";

        protected override void Draw()
        {
            var active = EditorSceneManager.GetActiveScene().path;
            bool playOn = Features.On(Feature.PlayStart);
            var recent = PersonalPrefs.RecentScenes.Where(p => p != active && File.Exists(p)).Take(3).ToList();
            if (recent.Count > 0 && Features.On(Feature.RecentScenes))
            {
                EditorGUILayout.LabelField("최근 씬", EditorStyles.miniLabel);
                using (new EditorGUILayout.HorizontalScope())
                    foreach (var p in recent)
                        if (GUILayout.Button(Path.GetFileNameWithoutExtension(p), EditorStyles.miniButton)) Pick(p);
                EditorGUILayout.Space(2);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (playOn) GUILayout.Label("▶ Play 시작", EditorStyles.miniLabel, GUILayout.Width(70));
                GUILayout.FlexibleSpace();
                GUILayout.Label("Build Settings 씬 + Assets", EditorStyles.miniLabel);
            }

            var start = PersonalPrefs.PlayStartScene;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var p in all)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (playOn)
                    {
                        EditorGUI.BeginChangeCheck();
                        bool on = GUILayout.Toggle(p == start, new GUIContent("", "이 씬에서 Play 시작"), GUILayout.Width(18));
                        if (EditorGUI.EndChangeCheck()) PlayStartScene.Set(on ? p : "");
                    }

                    var style = new GUIStyle(EditorStyles.label) { fontStyle = p == active ? FontStyle.Bold : FontStyle.Normal };
                    if (GUILayout.Button(new GUIContent(Path.GetFileNameWithoutExtension(p), p), style)) Pick(p);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(Path.GetDirectoryName(p).Replace('\\', '/'), EditorStyles.miniLabel);
                }
            }
            EditorGUILayout.EndScrollView();

            if (playOn) EditorGUILayout.LabelField("체크한 씬에서 Play 시작, 끝나면 보던 씬으로 돌아옴 · 다시 누르면 해제", EditorStyles.wordWrappedMiniLabel);
        }

        void Pick(string path)
        {
            Close();
            if (path == EditorSceneManager.GetActiveScene().path) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }
    }
}
