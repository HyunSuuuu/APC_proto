using System;

namespace MyCSVSystem
{
    /// <summary>
    /// CSV 원본에서 값을 관리하는 읽기 전용(Read-Only) ScriptableObject에 부착합니다.
    /// 인스펙터 편집이 잠기며, 런타임에는 CsvConfigOverlay를 통해 복사본에 CSV 값을 덮어씁니다.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class CsvReadOnlyAttribute : Attribute
    {
        public string SourceHint { get; }

        public CsvReadOnlyAttribute(string sourceHint = null)
        {
            SourceHint = sourceHint;
        }
    }
}
