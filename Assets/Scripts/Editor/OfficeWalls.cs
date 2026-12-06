using System.Collections.Generic;
using APC.Site;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 사무실 방 3곳 벽 다시 세우기 (M36-2 D2, 2026-12-02). 메뉴 `APC/Setup/Office Walls (벽 비교)`.
    /// 세 방(사장실 OPS · 사무실 DEV · 인사 담당실 HR) 모두 Wall_L + Wall_curve_L (M38-4 — 옛 방마다 다른 벽 비교).
    /// 프리팹 자식 `Walls`를 비우고 다시 만든다: 모서리 4개(회전 0 = +x+z), 변은 직선 조각 하나를 길이만큼 늘임, 앞(−z) 가운데 `Wall_door`, 문 위 · 바닥 방 이름.
    /// 조각 크기는 fbx에서 잰다 — 바깥 면이 칸 경계(±CellSize/2)에 닿게. 막기는 조각 메시와 따로, 변 · 모서리마다 높이 BlockHeight 상자
    /// (낮은 Wall은 CharacterController가 계단처럼 넘고 길찾기 높이 띠에도 안 걸렸다).
    /// 열린 씬의 세 방은 문이 동쪽(회전 270)을 보게 돌린다 — 세 방이 한 열로 서 있어 기본 0이면 문이 다음 방 · 잠긴 칸을 봄. 씬은 직접 저장.
    /// 낮은 세트 (2026-12-07 사용자): 같은 배치로 낮은 벽(`OfficeLow_{묶음}`, 꺼 둠)도 만든다 — 플레이어가 방에 들어가면 SiteWalls가 앞 변을 낮은 세트로 바꾼다.
    /// 낮은 세트엔 문 · 이름표 · 막기 · 모서리 콜라이더가 없다 (문 자리는 빈칸, 막기는 높은 세트 것). 방 벽은 컷아웃하지 않는다 (`OfficeWall_`, M_Prop).
    /// </summary>
    static class OfficeWalls
    {
        const string ModelRoot = "Assets/Art/Model/Prop/";
        const float FloorY = -0.04f; // 벽 밑면 = 바닥 타일 윗면(ModuleFloorEditor.ArtY −0.02)보다 조금 아래 — 밑면이 바닥과 겹쳐 깜빡이지 않게 (2026-12-02)
        const float BlockHeight = 3f;
        const float RoomYaw = 270f; // SiteLayout 사무실 3방 rotation과 같게
        const float OuterWallHalfDepth = 0.35f; // 바깥 벽 wall_outside_S · L 두께 0.7의 반 — 칸 경계 중심 (MCP 측정 2026-12-02)

        const float CapSink = 0.1f; // 늘림 조각이 바깥 벽 속으로 들어가는 길이 (2026-12-02, 벽 두께 0.7 안)

        const string MeshFolder = "Assets/Art/Model/OfficeWalls";
        // 조각을 변 · 모서리별로 묶어 메시 하나로 합친다 (조각마다 컷아웃이 따로 놀아 부자연스러웠음, 2026-12-02 사용자). 이름 끝 = 로컬 방향 (N=+z, E=+x, S=−z 문 쪽, W=−x)
        static readonly Dictionary<string, List<GameObject>> groups = new();

        static readonly (string prefab, string label, string straight, string curve, string lowStraight, string lowCurve)[] Rooms =
        {
            // 세 방 모두 높은 벽 Wall_L (M38-4, 2026-12-03 사용자). 낮은 세트는 높이 비교 (2026-12-07 사용자 `임시`): 사장실 Wall 0.3m · 사무실 Wall_S 1.5m, 인사 담당실 Wall_S
            ("Assets/Prefabs/Modules/Module_BossRoom.prefab", "사장실", "Wall_L", "Wall_curve_L", "Wall", "Wall_curve"),
            ("Assets/Prefabs/Modules/Module_Office.prefab", "사무실", "Wall_L", "Wall_curve_L", "Wall_S", "Wall_curve_S"),
            ("Assets/Prefabs/Modules/Module_HrRoom.prefab", "인사 담당실", "Wall_L", "Wall_curve_L", "Wall_S", "Wall_curve_S"),
        };

        [MenuItem("APC/Setup/Office Walls (벽 비교)")]
        static void Build()
        {
            var half = BuildKit.Database.Site.CellSize * 0.5f;
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Prop.mat");
            var door = Load("Wall_door");
            foreach (var room in Rooms)
            {
                var root = PrefabUtility.LoadPrefabContents(room.prefab);
                try
                {
                    var walls = root.transform.Find("Walls");
                    if (walls == null)
                    {
                        walls = new GameObject("Walls").transform;
                        walls.SetParent(root.transform, false);
                    }
                    for (var i = walls.childCount - 1; i >= 0; i--) Object.DestroyImmediate(walls.GetChild(i).gameObject);
                    groups.Clear();
                    BuildRoom(walls, Load(room.straight), Load(room.curve), door, material, half, room.label, false);
                    // 이름이 wall_로 시작하면 WallCutout 스캔이 컷아웃 재질로 바꾼다 — 방 벽은 컷아웃 안 함 (2026-12-07 사용자, 낮은 벽으로 대신)
                    Merge(walls, root.name, "OfficeWall_", material, true);
                    groups.Clear();
                    BuildRoom(walls, Load(room.lowStraight), Load(room.lowCurve), door, material, half, room.label, true);
                    Merge(walls, root.name + "_low", "OfficeLow_", material, false);
                    foreach (Transform child in walls)
                        if (child.name.Contains("cap_") || child.name.StartsWith("OfficeLow_")) child.gameObject.SetActive(false);
                    PrefabUtility.SaveAsPrefabAsset(root, room.prefab);
                    Debug.Log($"[OfficeWalls] {room.label} ← {room.straight} · {room.curve}, 낮은 세트 {room.lowStraight} · {room.lowCurve}: {walls.childCount}개");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            TurnSceneRooms();
        }

        /// <summary>열린 씬에 놓인 세 방을 RoomYaw로 (Undo 가능, 씬 저장은 사람이).</summary>
        static void TurnSceneRooms()
        {
            foreach (var module in Object.FindObjectsByType<SiteModule>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var source = PrefabUtility.GetCorrespondingObjectFromSource(module.gameObject);
                var path = source != null ? AssetDatabase.GetAssetPath(source) : null;
                if (System.Array.FindIndex(Rooms, r => r.prefab == path) < 0) continue;
                Undo.RecordObject(module.transform, "Office Walls");
                module.transform.rotation = Quaternion.Euler(0f, RoomYaw, 0f);
                EditorSceneManager.MarkSceneDirty(module.gameObject.scene);
                Debug.Log($"[OfficeWalls] 씬 {module.name} 회전 {RoomYaw}");
            }
        }

        static readonly string[] Corners = { "corner_NE", "corner_SE", "corner_SW", "corner_NW" }; // 회전 0 / 90 / 180 / 270

        static void Add(string group, GameObject piece)
        {
            if (!groups.TryGetValue(group, out var list)) groups[group] = list = new List<GameObject>();
            list.Add(piece);
        }

        /// <summary>묶음마다 조각 메시를 walls 로컬로 합쳐 `{MeshFolder}/{meshName}_{묶음}.asset`에 저장하고, 조각은 지운다. colliders = 모서리 MeshCollider (높은 세트만).</summary>
        static void Merge(Transform walls, string meshName, string prefix, Material material, bool colliders)
        {
            if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/Art/Model", "OfficeWalls");
            foreach (var (group, pieces) in groups)
            {
                var combine = new List<CombineInstance>();
                foreach (var piece in pieces)
                    foreach (var filter in piece.GetComponentsInChildren<MeshFilter>())
                        for (var sub = 0; sub < filter.sharedMesh.subMeshCount; sub++)
                            combine.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = sub, transform = walls.worldToLocalMatrix * filter.transform.localToWorldMatrix });
                var mesh = new Mesh { name = $"{meshName}_{group}", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.CombineMeshes(combine.ToArray(), true, true);
                mesh.RecalculateBounds();
                var path = $"{MeshFolder}/{mesh.name}.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(mesh, path);

                var go = new GameObject(prefix + group, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(walls, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                if (colliders && group.StartsWith("corner_"))
                {
                    // 곡선 벽 두께 그대로 막기. 위로 BlockHeight까지 늘림 — 낮은 Wall은 CharacterController가 계단처럼 넘는다
                    var block = new GameObject("CornerCollider_" + group, typeof(MeshCollider));
                    block.transform.SetParent(walls, false);
                    // 바닥(FloorY) 기준으로 늘린다 — 원점 기준이면 낮은 Wall(max.y −0.1)은 30배 돼 땅속(−12 ~ −3)으로 갔다 (2026-12-02 사용자)
                    var s = BlockHeight / Mathf.Max(0.05f, mesh.bounds.max.y - FloorY);
                    block.transform.localScale = new Vector3(1f, s, 1f);
                    block.transform.localPosition = new Vector3(0f, FloorY * (1f - s), 0f);
                    block.GetComponent<MeshCollider>().sharedMesh = mesh;
                }
                foreach (var piece in pieces) Object.DestroyImmediate(piece);
            }
            AssetDatabase.SaveAssets();
        }

        static GameObject Load(string name)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(ModelRoot + name + ".fbx");
            if (go == null) throw new System.IO.FileNotFoundException(ModelRoot + name + ".fbx");
            return go;
        }

        /// <summary>low = 낮은 세트: 같은 자리에 조각만 (문 · 이름표 · 막기 없음, 문 자리는 빈칸).</summary>
        static void BuildRoom(Transform walls, GameObject straight, GameObject curve, GameObject door, Material material, float half, string label, bool low)
        {
            var block = !low;
            // 직선: 회전 0에서 길이 = x, 두께 = z. 바깥 면이 칸 경계에 닿도록 중심선 = half − 두께/2
            var size = Measure(walls, straight).size;
            var line = half - size.z * 0.5f;

            // 모서리: 회전 0 = +x+z. 바깥 끝이 칸 경계에 닿게 축 위치를 정하고, 안쪽 끝(min)에서 직선이 시작
            var c = Measure(walls, curve);
            var pivot = half - c.max.x;
            var end = pivot + c.min.x;
            for (var i = 0; i < 4; i++)
            {
                var yaw = i * 90f;
                var turn = Quaternion.Euler(0f, yaw, 0f);
                Add(Corners[i], Place(walls, curve, yaw, turn * new Vector3(pivot, 0f, pivot), 1f, material));
                // 모서리 막기 = 합친 곡선 메시 그대로 MeshCollider (Merge). 상자 근사는 안 · 밖 구석에 파묻히거나 못 갔다 (2026-12-02 사용자)
            }

            var doorWidth = Measure(walls, door).size.x;
            Row(walls, straight, 0f, new Vector3(0f, 0f, line), Vector3.right, -end, end, size, material, "side_N", block);   // 뒤 (+z)
            Row(walls, straight, 90f, new Vector3(line, 0f, 0f), Vector3.forward, -end, end, size, material, "side_E", block); // 오른쪽 (+x)
            Row(walls, straight, 90f, new Vector3(-line, 0f, 0f), Vector3.forward, -end, end, size, material, "side_W", block);
            Row(walls, straight, 0f, new Vector3(0f, 0f, -line), Vector3.right, -end, -doorWidth * 0.5f, size, material, "side_S", block); // 앞 (−z) 문 양옆
            Row(walls, straight, 0f, new Vector3(0f, 0f, -line), Vector3.right, doorWidth * 0.5f, end, size, material, "side_S", block);

            // 늘림 조각 cap_{변}_{쪽}: 그 쪽 변이 바깥 벽에 닿아 꺼지면(SiteWalls.ShowOfficeWalls) 모서리 대신 바깥 벽 안쪽 면까지 잇는다. 처음엔 꺼 둠
            var reach = half - OuterWallHalfDepth + CapSink; // 끝면이 바깥 벽 안쪽 면과 같은 평면이면 깜빡임(z-fighting) — 벽 속으로 묻는다
            Row(walls, straight, 0f, new Vector3(0f, 0f, line), Vector3.right, end, reach, size, material, "cap_N_E", block);
            Row(walls, straight, 0f, new Vector3(0f, 0f, line), Vector3.right, -reach, -end, size, material, "cap_N_W", block);
            Row(walls, straight, 0f, new Vector3(0f, 0f, -line), Vector3.right, end, reach, size, material, "cap_S_E", block);
            Row(walls, straight, 0f, new Vector3(0f, 0f, -line), Vector3.right, -reach, -end, size, material, "cap_S_W", block);
            Row(walls, straight, 90f, new Vector3(line, 0f, 0f), Vector3.forward, end, reach, size, material, "cap_E_N", block);
            Row(walls, straight, 90f, new Vector3(line, 0f, 0f), Vector3.forward, -reach, -end, size, material, "cap_E_S", block);
            Row(walls, straight, 90f, new Vector3(-line, 0f, 0f), Vector3.forward, end, reach, size, material, "cap_W_N", block);
            Row(walls, straight, 90f, new Vector3(-line, 0f, 0f), Vector3.forward, -reach, -end, size, material, "cap_W_S", block);
            if (low) return;
            var doorPiece = Place(walls, door, 0f, new Vector3(0f, 0f, -line), 1f, material);
            Add("side_S_door", doorPiece); // 문은 따로 — 앞 변이 낮아지면 문만 꺼져 빈칸 (SiteWalls.ShowOfficeWalls, 2026-12-07 사용자). 이름에 side_S가 있어 변과 같이 켜고 꺼진다

            var top = BoundsOf(walls, doorPiece).max.y;
            var text = BuildKit.BillboardLabel(walls, label, new Vector3(0f, top + 0.9f, -line), 10f);
            text.name = "RoomLabel";
            text.rectTransform.sizeDelta = new Vector2(8f, 2f);
            var floor = BuildKit.FlatLabel(walls, label, new Vector3(0f, FloorY + 0.03f, -line + 3f), 10f, new Color(1f, 1f, 1f, 0.55f));
            floor.name = "RoomFloorLabel";
            floor.rectTransform.sizeDelta = new Vector2(8f, 2f);
        }

        /// <summary>from ~ to 구간을 직선 조각 하나를 길이만큼 늘여 채우고 구간 전체를 막는다.
        /// 한 조각 (2026-12-06 사용자): 1m 조각을 이으면 조각마다 막힌 끝면이 벽 속에 남아 컷아웃 구멍 안에 세로 줄로 보였다.</summary>
        static void Row(Transform walls, GameObject piece, float yaw, Vector3 lineCenter, Vector3 along, float from, float to, Vector3 pieceSize, Material material, string group, bool block)
        {
            var length = to - from;
            if (length <= 0.01f) return;
            Add(group, Place(walls, piece, yaw, lineCenter + along * ((from + to) * 0.5f), length / pieceSize.x, material));
            if (!block) return;
            var across = new Vector3(along.z, 0f, along.x);
            Blocker(walls, lineCenter + along * ((from + to) * 0.5f), along * length + across * pieceSize.z, group);
        }

        /// <summary>바닥부터 BlockHeight 높이의 보이지 않는 상자 `Blocker_{묶음}` (플레이어 CharacterController · 알바 SiteNavGrid 둘 다 막음). 묶음 이름으로 SiteWalls가 같이 켜고 끈다.</summary>
        static void Blocker(Transform walls, Vector3 center, Vector3 sizeXZ, string group)
        {
            var go = new GameObject("Blocker_" + group, typeof(BoxCollider));
            go.transform.SetParent(walls, false);
            go.transform.SetLocalPositionAndRotation(new Vector3(center.x, FloorY + BlockHeight * 0.5f, center.z), Quaternion.identity);
            go.GetComponent<BoxCollider>().size = new Vector3(Mathf.Abs(sizeXZ.x), BlockHeight, Mathf.Abs(sizeXZ.z));
        }

        /// <summary>조각을 놓고 경계 상자 중심(xz)을 center에 맞춘다. 벽 길이 방향(월드 축에 가장 가까운 로컬 축)을 stretch배.</summary>
        static GameObject Place(Transform walls, GameObject prefab, float yaw, Vector3 center, float stretch, Material material)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, walls);
            var t = go.transform;
            t.localRotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.localRotation;
            t.localScale = prefab.transform.localScale;
            t.localPosition = new Vector3(0f, FloorY, 0f);
            if (!Mathf.Approximately(stretch, 1f)) ScaleAlong(t, walls.rotation * Quaternion.Euler(0f, yaw, 0f) * Vector3.right, stretch);
            var b = BoundsOf(walls, go);
            t.localPosition += new Vector3(center.x - b.center.x, 0f, center.z - b.center.z);
            if (material != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var mats = new Material[r.sharedMaterials.Length];
                    for (var i = 0; i < mats.Length; i++) mats[i] = material;
                    r.sharedMaterials = mats;
                }
            return go;
        }

        /// <summary>월드 축 axis에 가장 가까운 로컬 축만 factor배 (SiteWalls.ScaleAlong과 같음 — fbx마다 길이 축이 다를 수 있다).</summary>
        static void ScaleAlong(Transform t, Vector3 axis, float factor)
        {
            var local = t.InverseTransformDirection(axis);
            var scale = t.localScale;
            float ax = Mathf.Abs(local.x), ay = Mathf.Abs(local.y), az = Mathf.Abs(local.z);
            if (ax >= ay && ax >= az) scale.x *= factor;
            else if (ay >= az) scale.y *= factor;
            else scale.z *= factor;
            t.localScale = scale;
        }

        static Bounds Measure(Transform walls, GameObject prefab)
        {
            var go = Place(walls, prefab, 0f, Vector3.zero, 1f, null);
            go.transform.localPosition = new Vector3(0f, FloorY, 0f);
            var b = BoundsOf(walls, go);
            Object.DestroyImmediate(go);
            return b;
        }

        /// <summary>렌더러 경계 상자 (walls 로컬 기준 — 프리팹 루트가 원점이라 월드와 같다).</summary>
        static Bounds BoundsOf(Transform walls, GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            b.center = walls.InverseTransformPoint(b.center);
            return b;
        }
    }
}
