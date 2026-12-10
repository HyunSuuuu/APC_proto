using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace EditorColors
{
    /// <summary>⑥ Play 시작 씬(개인 설정) · ⑪ 최근 씬 기록</summary>
    [InitializeOnLoad]
    public static class PlayStartScene
    {
        static PlayStartScene()
        {
            EditorSceneManager.sceneOpened += (scene, mode) => { if (mode == OpenSceneMode.Single) PersonalPrefs.AddRecent(scene.path); };
            // 에디터를 켤 때마다 저장해 둔 시작 씬을 다시 건다 (Play 진입 중에는 건드리지 않음)
            if (!EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.delayCall += Reapply;
            Features.Changed += Reapply; // 기능을 끄면 시작 씬 해제, 다시 켜면 복구
        }

        static void Reapply() => Apply(Features.On(Feature.PlayStart) ? PersonalPrefs.PlayStartScene : "");

        public static void Set(string path)
        {
            PersonalPrefs.PlayStartScene = path;
            Apply(path);
            EditorApplication.RepaintHierarchyWindow();
        }

        static void Apply(string path)
        {
            // Unity가 Play가 끝나면 보던 씬으로 되돌려 준다
            EditorSceneManager.playModeStartScene = !string.IsNullOrEmpty(path) && File.Exists(path)
                ? AssetDatabase.LoadAssetAtPath<SceneAsset>(path)
                : null;
        }
    }
}
