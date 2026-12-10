using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace EditorColors
{
    /// <summary>팀이 같이 쓰는 설정(폴더 색 · 메모, 오브젝트 아이콘, 구분선 색). ProjectSettings/EditorColors.asset 에 저장해 git으로 공유한다.</summary>
    [FilePath("ProjectSettings/EditorColors.asset", FilePathAttribute.Location.ProjectFolder)]
    public class EditorColorsSettings : ScriptableSingleton<EditorColorsSettings>
    {
        [Serializable]
        public class FolderEntry
        {
            public string guid;
            public bool hasColor;
            public Color color = Color.white;
            public bool area = true;
            public string memo = "";
        }

        [Serializable]
        public class IconEntry
        {
            public string objectId; // GlobalObjectId 문자열
            public string icon;     // "builtin:이름" 또는 "guid:에셋 GUID"
            public Color tint = Color.white;
        }

        [Serializable]
        public class SeparatorEntry
        {
            public string name;
            public Color color;
        }

        public List<FolderEntry> folders = new List<FolderEntry>();
        public List<IconEntry> icons = new List<IconEntry>();
        public List<SeparatorEntry> separators = new List<SeparatorEntry>();

        public static event Action Changed;

        Dictionary<string, FolderEntry> folderMap;

        public void Commit()
        {
            folders.RemoveAll(f => !f.hasColor && string.IsNullOrEmpty(f.memo));
            folderMap = null;
            Save(true);
            Changed?.Invoke();
        }

        public FolderEntry FindFolder(string guid)
        {
            if (folderMap == null) folderMap = folders.Where(f => !string.IsNullOrEmpty(f.guid)).GroupBy(f => f.guid).ToDictionary(g => g.Key, g => g.First());
            return folderMap.TryGetValue(guid, out var e) ? e : null;
        }

        public FolderEntry GetOrAddFolder(string guid)
        {
            var e = FindFolder(guid);
            if (e != null) return e;
            e = new FolderEntry { guid = guid };
            folders.Add(e);
            folderMap = null;
            return e;
        }

        public Color SeparatorColor(string name)
        {
            var e = separators.Find(s => s.name == name);
            if (e != null) return e.color;
            // 지정 안 했으면 이름으로 팔레트 하나를 고정으로 고른다
            int h = 0;
            foreach (char c in name) h = h * 31 + c;
            return Palette.Separator[Mathf.Abs(h) % Palette.Separator.Length];
        }

        public void SetSeparatorColor(string name, Color color)
        {
            var e = separators.Find(s => s.name == name);
            if (e == null) separators.Add(new SeparatorEntry { name = name, color = color });
            else e.color = color;
            Commit();
        }
    }

    public static class Palette
    {
        public static readonly (string name, Color color)[] Folder =
        {
            ("빨강", Hex("E5534B")), ("주황", Hex("F0883E")), ("노랑", Hex("D4A72C")), ("초록", Hex("57AB5A")), ("청록", Hex("39C5CF")),
            ("파랑", Hex("539BF5")), ("보라", Hex("986EE2")), ("분홍", Hex("E275AD")), ("회색", Hex("8C8C8C")),
        };

        public static readonly Color[] Separator =
        {
            Hex("3D6FA8"), Hex("4E8A52"), Hex("A8623D"), Hex("7A4EA8"), Hex("A83D5E"), Hex("3D8A8A"), Hex("8A7A3D"),
        };

        public static readonly Color[] IconTint =
        {
            Color.white, Hex("E5534B"), Hex("F0883E"), Hex("D4A72C"), Hex("57AB5A"), Hex("539BF5"), Hex("986EE2"),
        };

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            return c;
        }
    }

    /// <summary>개인 설정(즐겨찾기 · 최근 씬 · Play 시작 씬). 프로젝트별 EditorPrefs.</summary>
    public static class PersonalPrefs
    {
        static string Key(string name) => "EditorColors:" + Application.dataPath + ":" + name;

        static List<string> GetList(string name)
        {
            var raw = EditorPrefs.GetString(Key(name), "");
            return raw.Length == 0 ? new List<string>() : raw.Split('|').ToList();
        }

        static void SetList(string name, List<string> list) => EditorPrefs.SetString(Key(name), string.Join("|", list));

        public static List<string> Favorites => GetList("favorites");

        /// <summary>Project 창 내장 Favorites에 있으면 즐겨찾기 (거기서 직접 지운 것도 반영)</summary>
        public static bool IsFavorite(string guid)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            return BuiltinFavorites.Available ? BuiltinFavorites.Has(path) : Favorites.Contains(guid);
        }

        public static void SetFavorite(string guid, bool on)
        {
            BuiltinFavorites.Set(AssetDatabase.GUIDToAssetPath(guid), on);
            var list = Favorites; // 즐겨찾기 창용 목록도 같이 유지
            list.Remove(guid);
            if (on) list.Add(guid);
            SetList("favorites", list);
            FavoritesChanged?.Invoke();
        }

        public static event Action FavoritesChanged;

        public static List<string> RecentScenes => GetList("recent");

        public static void AddRecent(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            var list = RecentScenes;
            list.Remove(path);
            list.Insert(0, path);
            if (list.Count > 4) list.RemoveRange(4, list.Count - 4);
            SetList("recent", list);
        }

        public static string PlayStartScene
        {
            get => EditorPrefs.GetString(Key("playStart"), "");
            set => EditorPrefs.SetString(Key("playStart"), value ?? "");
        }
    }
}
