using System.Linq;
using APC.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 방 이름 매달린 안내판 (2026-12-11 사용자, 시안 02): 방 가운데 위, 천장에 매달린 **3D 판**(상자 메시 + 3D 글자).
    /// 판 = 진한 몸통 + 왼쪽 방 색 띠 + 크림 앞판 + 아이콘 칸(오브젝트 아이콘) + 이름 · 영문, 위로 와이어 2줄 · 금색 리벳 · 천장 고정쇠.
    /// 모듈 바로 아래 `RoomSign` (Walls 밖 — 벽 판정 · 그림자 · 컷아웃이 안내판 메시를 벽으로 보지 않게).
    /// OfficeWalls가 방을 세울 때 부르고, 메뉴 `APC/UI/Build Room Signs`는 네 방 안내판만 다시 만든다(벽 메시는 안 건드림).
    /// </summary>
    internal static class RoomSignBuilder
    {
        const string SignName = "RoomSign";
        const float Lift = 0.6f; // 판 아래끝 = 벽 윗면에서 이만큼 위, 방 가운데 (m) `임시`
        const float SignScale = 1.5f; // 안내판 전체 배율 — 모바일에서 잘 보이게 (2026-12-11 사용자) `임시`. 아래 치수는 배율 1 기준
        // 치수 (m) `임시` — 샘플 비율 그대로 1px = 1cm
        const float BoardH = 1.1f, Depth = 0.18f, Border = 0.08f, Bar = 0.22f, IconBox = 0.76f, Pad = 0.22f, Gap = 0.18f;
        const float WireH = 0.7f, Wire = 0.05f, Face = 0.04f;
        const float NameSize = 4.4f, EnSize = 2.2f; // TextMeshPro 3D 글자 크기 (10 ≈ 1m)

        static readonly Color Ink = Hex("#4A3728"), Cream = Hex("#FAF5EC"), Sub = Hex("#8A7058"), Rivet = Hex("#E6B645");

        // 방 이름 → 영문 · 방 색 · 아이콘 칸 바탕 · 아이콘 (샘플 '구역 텍스트 표시 UI샘플' 시안 02 색)
        static readonly (string ko, string en, string accent, string soft, string icon)[] Rooms =
        {
            ("인사 담당실", "HR DESK", "#C86D44", "#F4DFD4", "HrDesk"),
            ("사무실", "OFFICE", "#D49B35", "#F5E9CE", "OfficeComputer"),
            ("사장실", "CEO ROOM", "#4A3728", "#E6D9C5", "BossComputer"),
            ("휴게실", "LOUNGE", "#6F825A", "#E3EAD9", "Sofa"),
        };

        static readonly (string path, string label)[] Prefabs =
        {
            ("Assets/Prefabs/Modules/Module_BossRoom.prefab", "사장실"),
            ("Assets/Prefabs/Modules/Module_Office.prefab", "사무실"),
            ("Assets/Prefabs/Modules/Module_HrRoom.prefab", "인사 담당실"),
            ("Assets/Prefabs/Modules/Module_Rest.prefab", "휴게실"),
        };

        [MenuItem("APC/UI/Build Room Signs")]
        static void BuildAll()
        {
            foreach (var (path, label) in Prefabs)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var walls = root.transform.Find("Walls");
                    if (walls == null) { Debug.LogWarning($"[RoomSign] {path}: Walls 없음"); continue; }
                    // 벽 윗면 = 벽 메시 가장 높은 곳 (막 연 프리팹은 Renderer.bounds가 틀려 메시로)
                    var top = 0f;
                    foreach (var mf in walls.GetComponentsInChildren<MeshFilter>(true))
                        if (mf.sharedMesh != null) top = Mathf.Max(top, walls.InverseTransformPoint(mf.transform.TransformPoint(mf.sharedMesh.bounds.max)).y);
                    Build(walls, label, new Vector3(0f, top, 0f), RoomHalf(walls));
                    if (label == "휴게실") BuildRestStand(walls);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[RoomSign] {label} 안내판 (3D)");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }

        // 옛 안내판에 적어 둔 방 반 크기, 없으면 P4 방 기본 (벽 바깥 면 ±4.65)
        static float RoomHalf(Transform walls)
        {
            var old = walls.parent.Find(SignName)?.GetComponent<RoomSign>() ?? walls.Find("RoomLabel")?.GetComponent<RoomSign>();
            return old != null ? new SerializedObject(old).FindProperty("roomHalf").floatValue : 4.65f;
        }

        /// <summary>walls 옆(모듈 바로 아래)에 `RoomSign`. wallTop = 방 가운데 · 벽 윗면 높이 (walls 로컬), roomHalf = 방 반 크기 (방 안 판정). 옛 것(`RoomSign` · `Walls/RoomLabel`)은 지운다.</summary>
        public static RoomSign Build(Transform walls, string label, Vector3 wallTop, float roomHalf, string objectName = SignName)
        {
            var module = walls.parent;
            foreach (var old in new[] { module.Find(objectName), walls.Find("RoomLabel") })
                if (old != null) Object.DestroyImmediate(old.gameObject);

            var info = Rooms.FirstOrDefault(r => r.ko == label);
            if (info.ko == null) info = (label, "", "#8A7058", "#EFE4D2", null);

            var root = new GameObject(objectName, typeof(RoomSign)).transform;
            root.SetParent(module, false);
            root.localPosition = module.InverseTransformPoint(walls.TransformPoint(wallTop + Vector3.up * Lift)); // 판 아래끝
            root.localScale = Vector3.one * SignScale; // 판 아래끝(피벗)은 그대로, 위로 커짐
            root.rotation = Quaternion.Euler(0f, walls.eulerAngles.y, 0f); // 앞면(−z)이 문 쪽 — 문은 Walls 로컬 −z (2026-12-13 사용자). 뒷면에도 같은 내용

            // 글자 먼저 재서 판 폭을 정한다 (앞면 = 로컬 −z)
            var name = Text3D("Name", info.ko, NameSize, Ink);
            var en = string.IsNullOrEmpty(info.en) ? null : Text3D("En", info.en, EnSize, Sub);
            var textW = Mathf.Max(name.GetPreferredValues(info.ko).x, en != null ? en.GetPreferredValues(info.en).x : 0f);
            var w = Border * 2f + Bar + Pad + IconBox + Gap + textW + Pad;

            // 천장 고정쇠 + 와이어 + 리벳 (흔들리지 않음)
            foreach (var x in new[] { -w * 0.3f, w * 0.3f })
            {
                Box(root, "Mount", Ink, new Vector3(x, BoardH + WireH, 0f), new Vector3(0.22f, 0.06f, 0.22f));
                Box(root, "Wire", Ink, new Vector3(x, BoardH + WireH * 0.5f, 0f), new Vector3(Wire, WireH, Wire));
            }

            // 흔들리는 판 (피벗 = 위 가운데)
            var board = new GameObject("Board").transform;
            board.SetParent(root, false);
            board.localPosition = new Vector3(0f, BoardH, 0f);
            var cy = -BoardH * 0.5f;
            foreach (var x in new[] { -w * 0.3f, w * 0.3f })
                Ball(board, "Rivet", Rivet, new Vector3(x, 0.02f, 0f), 0.13f);
            Box(board, "Body", Ink, new Vector3(0f, cy, 0f), new Vector3(w, BoardH, Depth));
            var front = -Depth * 0.5f; // 몸통 앞면 z
            var innerH = BoardH - Border * 2f;
            var left = -w * 0.5f + Border;
            var face = new GameObject("Front").transform; // 앞면 내용 — 끝에 180° 돌린 복사본을 뒷면(Back)으로
            face.SetParent(board, false);
            Box(face, "Bar", Hex(info.accent), new Vector3(left + Bar * 0.5f, cy, front - Face * 0.5f), new Vector3(Bar, innerH, Face));
            var panelW = w - Border * 2f - Bar;
            Box(face, "Panel", Cream, new Vector3(left + Bar + panelW * 0.5f, cy, front - Face * 0.5f), new Vector3(panelW, innerH, Face));
            var panelFront = front - Face;
            var iconX = left + Bar + Pad + IconBox * 0.5f;
            Box(face, "IconBox", Hex(info.soft), new Vector3(iconX, cy, panelFront - 0.015f), new Vector3(IconBox, IconBox, 0.03f));
            var sprite = info.icon != null ? AssetDatabase.LoadAllAssetsAtPath($"Assets/Art/Icons/Objects/{info.icon}.png").OfType<Sprite>().FirstOrDefault() : null;
            if (sprite != null)
            {
                var icon = new GameObject("Icon", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                icon.transform.SetParent(face, false);
                icon.transform.localPosition = new Vector3(iconX, cy, panelFront - 0.035f);
                icon.sprite = sprite;
                icon.transform.localScale = Vector3.one * ((IconBox - 0.1f) / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y));
            }
            var textX = iconX + IconBox * 0.5f + Gap;
            PlaceText(name, face, textX, cy + (en != null ? 0.12f : 0f), panelFront - 0.01f, textW);
            if (en != null) PlaceText(en, face, textX, cy - 0.24f, panelFront - 0.01f, textW);
            var back = Object.Instantiate(face, board); // 뒷면 = 앞면을 판 가운데 세로축으로 180° — 띠는 보는 쪽 왼쪽, 글자도 바로 읽힘
            back.name = "Back";
            back.localRotation = Quaternion.Euler(0f, 180f, 0f);
            for (var i = 0; i < face.childCount; i++) back.GetChild(i).localPosition = face.GetChild(i).localPosition; // 복사된 TMP 위치가 (0,0)으로 풀리는 일이 있음

            var sign = root.GetComponent<RoomSign>();
            BuildKit.SetRef(sign, "board", board);
            BuildKit.SetFloat(sign, "roomHalf", roomHalf);
            return sign;
        }

        const string StandName = "RestStatusStand";
        const float StandGap = 0.85f; // 입간판 발 ~ 문 바깥 면 (m) — 0.25면 휴식 인원 글자가 벽에 가려 띄움 (2026-12-13 사용자) `임시`
        const float StandW = 0.8f, StandL = 1.3f, StandTilt = 14f, StandThick = 0.05f, StandHeader = 0.26f; // 입간판 치수 (m · 도) `임시`

        /// <summary>
        /// 휴게실 문 옆 바깥에 A자 입간판(`RestStatusStand`, 2026-12-11 사용자) — 양면 = 진한 몸통 + 방 색 머리띠(휴게실) + 크림 판 + 상태 아이콘.
        /// 위치 = 문 메시(`OfficeWall_side_S_door`, 합친 뒤) 오른쪽(+x) 옆 · 문 바깥(−z). 모듈 바로 아래 (Walls 밖), 콜라이더 없음. 옛 것은 지운다.
        /// </summary>
        public static void BuildRestStand(Transform walls)
        {
            var module = walls.parent;
            var old = module.Find(StandName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var door = walls.Find("OfficeWall_side_S_door")?.GetComponent<MeshFilter>();
            if (door == null || door.sharedMesh == null) { Debug.LogWarning("[RoomSign] 휴게실 문 메시(OfficeWall_side_S_door) 없음 — 입간판 안 만듦"); return; }
            var b = door.sharedMesh.bounds; // 합친 메시는 walls 로컬 좌표

            var root = new GameObject(StandName, typeof(RestStatusStand)).transform;
            root.SetParent(module, false);
            var footZ = StandL * Mathf.Sin(StandTilt * Mathf.Deg2Rad);
            root.localPosition = module.InverseTransformPoint(walls.TransformPoint(new Vector3(b.max.x + StandW * 0.5f + 0.35f, 0f, b.min.z - footZ - StandGap)));
            root.localRotation = walls.localRotation;

            var top = StandL * Mathf.Cos(StandTilt * Mathf.Deg2Rad);
            Box(root, "Hinge", Ink, new Vector3(0f, top, 0f), new Vector3(StandW + 0.06f, 0.07f, 0.14f));
            var accent = Hex(Rooms.First(r => r.ko == "휴게실").accent);
            var sprite = Resources.LoadAll<Sprite>("Breakroom/GreenCheck").FirstOrDefault();
            var icons = new SpriteRenderer[2];
            for (var i = 0; i < 2; i++)
            {
                // 위 경첩을 축으로 기운 판 — 0 = 앞(−z, 문 바깥 쪽), 1 = 뒤(+z). 판 로컬 −z가 보이는 면
                var leg = new GameObject(i == 0 ? "Front" : "Back").transform;
                leg.SetParent(root, false);
                leg.localPosition = new Vector3(0f, top, 0f);
                leg.localRotation = Quaternion.Euler(StandTilt, i == 0 ? 0f : 180f, 0f);
                var cy = -StandL * 0.5f;
                var face = -StandThick * 0.5f;
                Box(leg, "Body", Ink, new Vector3(0f, cy, 0f), new Vector3(StandW, StandL, StandThick));
                Box(leg, "Header", accent, new Vector3(0f, -0.05f - StandHeader * 0.5f, face - 0.01f), new Vector3(StandW - 0.1f, StandHeader, 0.02f));
                var panelTop = -0.05f - StandHeader - 0.03f;
                var panelBottom = -StandL + 0.12f;
                Box(leg, "Panel", Cream, new Vector3(0f, (panelTop + panelBottom) * 0.5f, face - 0.01f), new Vector3(StandW - 0.1f, panelTop - panelBottom, 0.02f));
                var title = Text3D("Title", "휴게실", 1.9f, Cream);
                title.alignment = TextAlignmentOptions.Center;
                title.transform.SetParent(leg, false);
                title.rectTransform.sizeDelta = new Vector2(StandW - 0.1f, StandHeader);
                title.transform.localPosition = new Vector3(0f, -0.05f - StandHeader * 0.5f, face - 0.025f);
                var icon = new GameObject("StatusIcon", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                icon.transform.SetParent(leg, false);
                icon.transform.localPosition = new Vector3(0f, (panelTop + panelBottom) * 0.5f, face - 0.03f);
                icon.sprite = sprite;
                if (sprite != null) icon.transform.localScale = Vector3.one * (0.55f / sprite.bounds.size.y);
                icons[i] = icon;
            }

            var stand = root.GetComponent<RestStatusStand>();
            var so = new SerializedObject(stand);
            var list = so.FindProperty("icons");
            list.arraySize = icons.Length;
            for (var i = 0; i < icons.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = icons[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static TextMeshPro Text3D(string name, string text, float size, Color color)
        {
            var t = new GameObject(name, typeof(TextMeshPro)).GetComponent<TextMeshPro>();
            t.font = BuildKit.TitleFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.alignment = TextAlignmentOptions.Left;
            return t;
        }

        static void PlaceText(TextMeshPro t, Transform board, float left, float y, float z, float width)
        {
            t.transform.SetParent(board, false);
            t.rectTransform.pivot = new Vector2(0f, 0.5f);
            t.rectTransform.sizeDelta = new Vector2(width + 0.05f, t.fontSize * 0.13f);
            t.transform.localPosition = new Vector3(left, y, z);
        }

        static void Box(Transform parent, string name, Color color, Vector3 center, Vector3 size) => Prim(PrimitiveType.Cube, parent, name, color, center, size);

        static void Ball(Transform parent, string name, Color color, Vector3 center, float size) => Prim(PrimitiveType.Sphere, parent, name, color, center, Vector3.one * size);

        static void Prim(PrimitiveType type, Transform parent, string name, Color color, Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Material(color);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // 색마다 재질 하나 (APC/Flat + 고정 빛 — 면마다 밝기가 달라 입체로 보임, 시간대 색도 받음)
        static Material Material(Color color)
        {
            const string folder = "Assets/Art/Materials/RoomSign";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Art/Materials", "RoomSign");
            var path = $"{folder}/M_RoomSign_{ColorUtility.ToHtmlStringRGB(color)}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("APC/Flat"));
            material.EnableKeyword("_LAMBERT");
            material.SetFloat("_Lambert", 1f);
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
