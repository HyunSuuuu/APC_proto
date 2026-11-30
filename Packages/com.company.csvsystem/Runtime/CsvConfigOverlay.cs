using System;
using System.Reflection;
using UnityEngine;

namespace MyCSVSystem
{
    /// <summary>
    /// CsvTableReader로 읽은 TableData의 행 값을 대상 객체나 런타임 ScriptableObject 복사본에 덮어씁니다.
    /// 원본 .asset 파일을 오염시키지 않고 CSV 값을 런타임에 반영할 때 사용합니다.
    /// </summary>
    public static class CsvConfigOverlay
    {
        private const BindingFlags FieldFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>
        /// table에서 rowId 행을 찾아 target 객체의 필드에 덮어씁니다.
        /// public 필드와 [SerializeField] 필드를 대상으로 하며, 대소문자·언더스코어 차이를 무시해 컬럼을 매칭합니다.
        /// </summary>
        public static bool ApplyRow(TableData table, string rowId, object target)
        {
            if (table == null)
            {
                Debug.LogWarning("[CsvConfigOverlay] TableData가 null입니다.");
                return false;
            }

            if (target == null)
            {
                Debug.LogWarning("[CsvConfigOverlay] target 객체가 null입니다.");
                return false;
            }

            if (string.IsNullOrEmpty(rowId))
            {
                Debug.LogWarning("[CsvConfigOverlay] rowId가 비어 있습니다.");
                return false;
            }

            if (!table.TryGetRow(rowId, out RowEntity row) || row == null)
            {
                Debug.LogWarning($"[CsvConfigOverlay] 행 '{rowId}'을(를) 찾을 수 없습니다.");
                return false;
            }

            for (Type type = target.GetType();
                 type != null && type != typeof(object) && type != typeof(ScriptableObject) && type != typeof(MonoBehaviour);
                 type = type.BaseType)
            {
                FieldInfo[] fields = type.GetFields(FieldFlags);
                for (int i = 0; i < fields.Length; i++)
                {
                    FieldInfo field = fields[i];
                    if (field.IsInitOnly || field.IsLiteral) continue;
                    if (field.IsNotSerialized || field.IsDefined(typeof(CsvIgnoreAttribute), true)) continue;
                    if (!field.IsPublic && !field.IsDefined(typeof(SerializeField), true)) continue;

                    string columnName = GetColumnName(field);
                    if (!row.TryGetRaw(columnName, out object raw)) continue;

                    bool isList = StatValue.TryGetListElementType(field.FieldType, out _);
                    if (!isList && field.FieldType != typeof(string) && raw is string text && string.IsNullOrWhiteSpace(text))
                        continue;

                    if (!StatValue.TryConvert(raw, field.FieldType, out object converted))
                    {
                        Debug.LogWarning($"[CsvConfigOverlay] '{rowId}' 행의 '{columnName}' 값 '{raw}'을(를) {type.Name}.{field.Name}({field.FieldType.Name})로 변환할 수 없습니다.");
                        continue;
                    }

                    field.SetValue(target, converted);
                }
            }

            return true;
        }

        /// <summary>
        /// source의 메모리 복사본을 UnityEngine.Object.Instantiate로 생성한 뒤 ApplyRow를 적용해 반환합니다.
        /// 에디터 원본 .asset 파일은 변경되지 않습니다.
        /// </summary>
        public static T CreateRuntimeCopy<T>(T source, TableData table, string rowId) where T : ScriptableObject
        {
            if (source == null)
            {
                Debug.LogWarning("[CsvConfigOverlay] source ScriptableObject가 null입니다.");
                return null;
            }

            T copy = UnityEngine.Object.Instantiate(source);
            copy.name = string.IsNullOrEmpty(rowId) ? $"{source.name}_Runtime" : $"{source.name}_{rowId}";
            ApplyRow(table, rowId, copy);
            return copy;
        }

        private static string GetColumnName(FieldInfo field)
        {
            var attribute = field.GetCustomAttribute<CsvColumnAttribute>(true);
            return attribute != null && !string.IsNullOrEmpty(attribute.Name) ? attribute.Name : field.Name;
        }
    }
}
