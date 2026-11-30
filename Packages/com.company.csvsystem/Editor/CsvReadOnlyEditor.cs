using System.Reflection;
using UnityEditor;

namespace MyCSVSystem.Editor
{
    /// <summary>
    /// CsvReadOnlyScriptableObject를 상속한 ScriptableObject 인스펙터를 읽기 전용으로 표시합니다.
    /// 일반 ScriptableObject에는 바인딩되지 않으므로 기본 GenericInspector가 그대로 유지됩니다.
    /// </summary>
    [CustomEditor(typeof(CsvReadOnlyScriptableObject), true)]
    public class CsvReadOnlyEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (target == null)
            {
                DrawDefaultInspector();
                return;
            }

            var attr = target.GetType().GetCustomAttribute<CsvReadOnlyAttribute>(true);
            string message = attr != null && !string.IsNullOrEmpty(attr.SourceHint)
                ? $"CSV 원본에서 관리되는 보기 전용(Read-Only) SO입니다.\n원본: {attr.SourceHint}"
                : "CSV 원본에서 관리되는 보기 전용(Read-Only) SO입니다.";

            EditorGUILayout.HelpBox(message, MessageType.Info);
            EditorGUI.BeginDisabledGroup(true);
            DrawDefaultInspector();
            EditorGUI.EndDisabledGroup();
        }
    }
}
