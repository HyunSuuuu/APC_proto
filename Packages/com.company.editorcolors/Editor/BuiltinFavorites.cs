using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace EditorColors
{
    /// <summary>
    /// ⑩ 즐겨찾기 = Project 창 Assets 위의 Unity 내장 Favorites 목록에 폴더를 넣고 뺀다.
    /// 내장 API(SavedSearchFilters)는 internal이라 리플렉션으로 부른다. 못 찾으면 false → 즐겨찾기 창만 쓴다.
    /// </summary>
    static class BuiltinFavorites
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;

        static readonly Type SavedType = typeof(Editor).Assembly.GetType("UnityEditor.SavedSearchFilters");
        static readonly Type FilterType = typeof(Editor).Assembly.GetType("UnityEditor.SearchFilter");
        static bool warned;

        public static bool Available => List() != null && FilterType?.GetProperty("folders", Any) != null && Method("AddSavedFilter", 3) != null && Method("RemoveSavedFilter", 1) != null;

        public static bool Has(string path) => FindId(path) != null;

        /// <summary>성공하면 true. 내장 API가 없거나 실패하면 false.</summary>
        public static bool Set(string path, bool on)
        {
            try
            {
                if (!Available) return Fail(null);
                var id = FindId(path);
                if (on && id == null)
                {
                    var filter = Activator.CreateInstance(FilterType, true);
                    FilterType.GetProperty("folders", Any).SetValue(filter, new[] { path });
                    Method("AddSavedFilter", 3).Invoke(null, new object[] { Path.GetFileName(path), filter, 16f });
                }
                else if (!on && id != null)
                {
                    var remove = Method("RemoveSavedFilter", 1);
                    remove.Invoke(null, new[] { ConvertTo(id, remove.GetParameters()[0].ParameterType) });
                }
                EditorApplication.RepaintProjectWindow();
                return true;
            }
            catch (Exception e)
            {
                return Fail(e);
            }
        }

        static object FindId(string path)
        {
            var list = List();
            if (list == null) return null;
            foreach (var item in list)
            {
                var t = item.GetType();
                var filter = t.GetField("m_Filter", Any)?.GetValue(item);
                if (filter == null) continue;
                if (FilterType.GetProperty("folders", Any)?.GetValue(filter) is string[] folders && folders.Length == 1 && folders[0] == path)
                    return t.GetField("m_ID", Any)?.GetValue(item);
            }
            return null;
        }

        static IList List()
        {
            if (SavedType == null) return null;
            var inst = SavedType.GetProperty("instance", Any)?.GetValue(null);
            return inst == null ? null : SavedType.GetField("m_SavedFilters", Any)?.GetValue(inst) as IList;
        }

        static MethodInfo Method(string name, int args)
        {
            if (SavedType == null) return null;
            foreach (var m in SavedType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                if (m.Name == name && m.GetParameters().Length == args) return m;
            return null;
        }

        /// <summary>Unity 6.3: 저장된 ID는 EntityId인데 RemoveSavedFilter는 int를 받는다 → 형 변환 연산자로 바꿈</summary>
        static object ConvertTo(object value, Type target)
        {
            if (value == null || target.IsInstanceOfType(value)) return value;
            foreach (var m in value.GetType().GetMethods(BindingFlags.Public | BindingFlags.Static))
                if ((m.Name == "op_Implicit" || m.Name == "op_Explicit") && m.ReturnType == target && m.GetParameters()[0].ParameterType == value.GetType())
                    return m.Invoke(null, new[] { value });
            return Convert.ChangeType(value, target);
        }

        static bool Fail(Exception e)
        {
            if (!warned) Debug.LogWarning("[EditorColors] Unity 내장 Favorites에 넣지 못했습니다. 즐겨찾기 창(Window/Editor Colors/즐겨찾기)을 쓰세요. " + e?.Message);
            warned = true;
            return false;
        }
    }
}
