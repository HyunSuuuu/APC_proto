using System;
using UnityEditor;
using UnityEngine;

namespace EditorColors
{
    /// <summary>기능 번호. README 표의 ①~⑪과 같은 순서.</summary>
    public enum Feature
    {
        FolderColor, FolderArea, ObjectIcon, SceneSwitch, Separator, PlayStart,
        ComponentIcons, ActiveToggle, FolderMemo, Favorites, RecentScenes,
    }

    /// <summary>기능 켜고 끄기 (개인 설정, 기본은 모두 켬). Tools → Editor Colors → 기능 선택.</summary>
    public static class Features
    {
        static readonly string[] Labels =
        {
            "① 폴더 색", "② 하위 영역 그라데이션", "③ 오브젝트 아이콘", "④ 씬 전환", "⑤ 구분선 오브젝트", "⑥ Play 시작 씬",
            "⑦ 컴포넌트 아이콘", "⑧ 활성 토글", "⑨ 폴더 메모", "⑩ 즐겨찾기 바", "⑪ 최근 씬",
        };

        public static event Action Changed;

        public static bool On(Feature f) => PersonalPrefs.GetBool("feature:" + f, true);

        public static void Set(Feature f, bool on)
        {
            PersonalPrefs.SetBool("feature:" + f, on);
            Changed?.Invoke();
            EditorApplication.RepaintHierarchyWindow();
            EditorApplication.RepaintProjectWindow();
        }

        public static string Label(Feature f) => Labels[(int)f];
    }

    public class FeaturesPopup : DropWindow
    {
        [MenuItem("Tools/Editor Colors/기능 선택...")]
        static void Open() => OpenNearFocused<FeaturesPopup>(new Vector2(240, 300));

        protected override string Title => "쓸 기능 선택 (개인 설정)";

        protected override void Draw()
        {
            foreach (Feature f in Enum.GetValues(typeof(Feature)))
            {
                EditorGUI.BeginChangeCheck();
                bool on = EditorGUILayout.ToggleLeft(Features.Label(f), Features.On(f));
                if (EditorGUI.EndChangeCheck()) Features.Set(f, on);
            }
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("끈 기능은 그리지 않고 클릭도 받지 않는다. 저장된 색 · 아이콘은 지우지 않는다.", EditorStyles.wordWrappedMiniLabel);
        }
    }
}
