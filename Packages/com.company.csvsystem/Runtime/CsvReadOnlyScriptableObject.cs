using UnityEngine;

namespace MyCSVSystem
{
    /// <summary>
    /// CSV 원본에서 값을 관리하는 읽기 전용(Read-Only) ScriptableObject의 베이스 클래스입니다.
    /// 이 클래스를 상속하면 에디터 인스펙터가 잠기며([CsvReadOnlyEditor]),
    /// 일반 ScriptableObject의 기본 인스펙터(GenericInspector)에는 영향을 주지 않습니다.
    /// </summary>
    public abstract class CsvReadOnlyScriptableObject : ScriptableObject
    {
    }
}
