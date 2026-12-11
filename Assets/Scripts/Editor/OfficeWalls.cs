using System.Collections.Generic;
using APC.Site;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 사무실 방 3곳 벽 다시 세우기 (M36-2 D2, 2026-12-02). 메뉴 `APC/Setup/Office Walls (벽 비교)`.
    /// 세 방(사장실 OPS · 사무실 DEV · 인사 담당실 HR) 모두 P4 Wall + Wall_curve (옛 Wall_L은 2026-12-11까지).
    /// 프리팹 자식 `Walls`를 비우고 다시 만든다: 모서리 4개(회전 0 = +x+z), 변은 직선 조각 하나를 길이만큼 늘임, 앞(−z) 가운데 `Wall_door`, 문 위 · 바닥 방 이름.
    /// 조각 크기는 fbx에서 잰다 — 바깥 면이 칸 경계(±CellSize/2)에 닿게. 막기는 조각 메시와 따로, 변 · 모서리마다 높이 BlockHeight 상자
    /// (낮은 Wall은 CharacterController가 계단처럼 넘고 길찾기 높이 띠에도 안 걸렸다).
    /// 열린 씬의 세 방은 문이 동쪽(회전 270)을 보게 돌린다 — 세 방이 한 열로 서 있어 기본 0이면 문이 다음 방 · 잠긴 칸을 봄. 씬은 직접 저장.
    /// **바뀜** (2026-12-10 · 12-11 사용자): 세 방 모두 P4 벽 · 바닥(Assets/Prefabs/P4, 재질 M_P4Wall · M_P4). 벽 바깥 면 4.65m(타일 경계 안쪽), 방 안 Floor_inside · 벽 밑 줄 Floor_half · Floor_half_curve(12-11) · 방 밖 띠 Floor_store.
    /// 방 벽(`OfficeWall_`, M_Prop)은 SiteWalls가 카메라 → 플레이어 선분에 걸린 변만 컷아웃한다 (M41-3). 낮은 세트(2026-12-07)는 M41-3에서 삭제.
    /// </summary>
    static class OfficeWalls
    {
        const string ModelRoot = "Assets/Art/Model/Prop/";
        const float FloorY = -0.04f; // 벽 밑면 = 바닥 타일 윗면(ModuleFloorEditor.ArtY −0.02)보다 조금 아래 — 밑면이 바닥과 겹쳐 깜빡이지 않게 (2026-12-02)
        const float BlockHeight = 3f;
        const float RoomYaw = 270f; // SiteLayout 사무실 3방 rotation과 같게
        const float OuterWallHalfDepth = 0.35f; // 바깥 벽 wall_outside_S · L 두께 0.7의 반 — 칸 경계 중심 (MCP 측정 2026-12-02)

        const float CapSink = 0.1f; // 늘림 조각이 바깥 벽 속으로 들어가는 길이 (2026-12-02, 벽 두께 0.7 안)
        const float RoomSize = 10f; // 방 바깥 면 한 변 (m) — 칸(12m)에서 사방 1m 안쪽 (M42-6, 2026-12-08 사용자 — 11m에서 10m로 바뀜). 바깥 벽 쪽은 cap이 칸 경계 바깥 벽까지 잇는다

        const string MeshFolder = "Assets/Art/Model/OfficeWalls";
        const string BasicFloorModule = "Assets/Prefabs/Modules/Module_Empty.prefab"; // 방 밖 띠를 채울 빈 공장 칸 바닥 (floor_basic8)
        // 조각을 변 · 모서리별로 묶어 메시 하나로 합친다 (조각마다 컷아웃이 따로 놀아 부자연스러웠음, 2026-12-02 사용자). 이름 끝 = 로컬 방향 (N=+z, E=+x, S=−z 문 쪽, W=−x)
        static readonly Dictionary<string, List<GameObject>> groups = new();

        static readonly (string prefab, string label, string straight, string curve, bool p4)[] Rooms =
        {
            // p4 = P4 벽 · 바닥 (2026-12-10 사장실, 2026-12-11 사무실 · 인사 담당실도 — 사장실과 같은 배치: 벽 밑면이 바깥 둘째 줄 타일 안, 안쪽 8 × 8)
            ("Assets/Prefabs/Modules/Module_BossRoom.prefab", "사장실", "Wall", "Wall_curve", true),
            ("Assets/Prefabs/Modules/Module_Office.prefab", "사무실", "Wall", "Wall_curve", true),
            ("Assets/Prefabs/Modules/Module_HrRoom.prefab", "인사 담당실", "Wall", "Wall_curve", true),
            ("Assets/Prefabs/Modules/Module_Rest.prefab", "휴게실", "Wall", "Wall_curve", true), // 2026-12-11 사용자: 휴게실도 사무실 벽 규칙
        };

        // P4 (2026-12-10 사용자): 벽은 바깥 면이 방 경계(±5m)에서 P4Inset 안쪽 — fbx 피벗이 타일 경계, 몸체가 0.35 안. 팔레트는 background_pallet
        const string P4Root = "Assets/Prefabs/P4/";
        const string P4MeshName = "P4Room"; // P4 세 방은 크기 · 모델이 같아 합친 메시 한 벌을 같이 쓴다 (2026-12-11 사용자 — 방마다 따로 굽던 것)
        const float P4Inset = 0.35f;
        const float P4FaceU = 0.17f; // P4 벽 면 팔레트 u (문틀 0.05)
        static float faceU = 0.05f; // 그라데이션을 넣을 벽 면 팔레트 u — 옛 벽 u ≈ 0.05

        [MenuItem("APC/Setup/Office Walls (벽 비교)")]
        static void Build()
        {
            foreach (var room in Rooms) BuildPrefab(room.prefab);
            AssetDatabase.SaveAssets(); // 다시 합친 메시 에셋(SetDirty)을 디스크에
            TurnSceneRooms();
        }

        /// <summary>방 하나만 다시 세운다 (MCP에서 사장실만 돌릴 때 — 다른 방 메시 에셋을 다시 만들지 않게).</summary>
        static void BuildPrefab(string prefab)
        {
            var room = System.Array.Find(Rooms, r => r.prefab == prefab);
            var cellHalf = BuildKit.Database.Site.CellSize * 0.5f;
            var half = Mathf.Min(RoomSize * 0.5f, cellHalf);
            var material = room.p4 ? P4Material(WallMaterialPath, "M_P4Wall") : WallMaterial();
            var floorMaterial = room.p4 ? P4Material("Assets/Art/Materials/M_Prop.mat", "M_P4") : AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Prop.mat");
            var door = room.p4 ? Load(P4Root, "Wall_door") : Load("Wall_door");
            faceU = room.p4 ? P4FaceU : 0.05f;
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
                    var model = room.p4 ? P4Root : ModelRoot;
                    BuildRoom(walls, Load(model, room.straight), Load(model, room.curve), door, material, half - (room.p4 ? P4Inset : 0f), cellHalf, room.label, room.p4 ? 180f : 0f);
                    // 이름이 wall_로 시작하면 WallCutout 스캔이 컷아웃 재질로 바꾼다 — 방 벽은 SiteWalls가 걸린 변만 뚫는다 (WallCutout.Force, M41-3)
                    Merge(walls, room.p4 ? P4MeshName : root.name, "OfficeWall_", material);
                    groups.Clear();
                    if (room.p4) P4FloorArt(root.transform, walls, half, floorMaterial);
                    StripFloor(root.transform, walls, half, room.p4 ? Load(P4Root, "Floor_store") : null, floorMaterial);
                    Merge(walls, room.p4 ? P4MeshName : root.name, "OfficeFloor_", floorMaterial);
                    foreach (Transform child in walls)
                    {
                        if (child.name.Contains("cap_")) child.gameObject.SetActive(false);
                        if (child.name.StartsWith("OfficeHalfFloor_")) child.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        if (child.name.StartsWith("OfficeFloor_"))
                        {
                            var zone = child.name.Substring(child.name.Length - 2); // 처음 = 벽이 다 선 모습: 띠(W · E · S · N)만 공장 바닥
                            var band = zone.IndexOfAny(new[] { 'W', 'E', 'S', 'N' }) >= 0;
                            child.gameObject.SetActive(child.name.Contains("basic_") == band);
                            child.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        }
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, room.prefab);
                    Debug.Log($"[OfficeWalls] {room.label} ← {room.straight} · {room.curve}: {walls.childCount}개");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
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

        /// <summary>
        /// 방 바닥을 축마다 5구간으로 나눈다 (2026-12-09 사용자 — 방 안 늘 8 × 8): 띠(방 밖 1m, x = W · E, z = S · N) · 가장자리 줄(벽 밑 1m, x = L · R, z = D · U) · 안쪽(0).
        /// 글자는 대소문자만 다르면 안 됨 — 메시 파일 이름이 겹쳐(Windows) 서로 덮어썼다. 안쪽 8 × 8(`00`)만 `FloorArt`에 남겨 합치기(ModuleFloor)에 두고,
        /// 나머지 타일은 렌더러를 꺼 구역별 `floor_{x}{z}`(예: `floor_W0` · `floor_RU`)로 모아
        /// `OfficeFloor_floor_..`로 합친다. 같은 구역의 빈 공장 칸(Module_Empty) 타일(floor_basic, 회전 그대로)은 `basic_{x}{z}`.
        /// 방이 바깥 벽 쪽으로 1줄 옮겨 갈 때(SiteWalls.ShowOfficeWalls) 구역마다 방 안이면 floor_, 밖이면 basic_을 켠다. 처음 = 벽이 다 선 모습 (띠만 basic_).
        /// </summary>
        static void StripFloor(Transform root, Transform walls, float half, GameObject store, Material material)
        {
            var art = root.Find("FloorArt");
            var basicArt = AssetDatabase.LoadAssetAtPath<GameObject>(BasicFloorModule).transform.Find("FloorArt");
            if (art == null) return;
            foreach (var renderer in art.GetComponentsInChildren<MeshRenderer>(true))
            {
                var local = root.InverseTransformPoint(MeshBounds(renderer).center); // 타일 피벗은 모서리라 가운데로 나눔 — 피벗으로 나누면 반 칸 밀려 빈 구역 · 빠진 줄이 생겼다 (2026-12-09)
                var sides = Zone(local.x, half, 'W', 'L', 'R', 'E') + Zone(local.z, half, 'S', 'D', 'U', 'N');
                renderer.enabled = sides == "00";
                if (renderer.enabled) continue;
                Add("floor_" + sides, Object.Instantiate(renderer.gameObject, walls, true));
                if (store != null)
                {
                    // P4: 방 밖 = 매장 바닥 Floor_store (2026-12-10 사용자)
                    Add("basic_" + sides, PlaceTile(walls, store, 0f, MeshBounds(renderer), material));
                    continue;
                }
                var cell = renderer.name.Substring(renderer.name.IndexOf('_')); // "_x_z" — 같은 12 × 12 격자
                foreach (Transform basic in basicArt)
                {
                    if (!basic.name.EndsWith(cell)) continue;
                    var copy = Object.Instantiate(basic.gameObject, walls);
                    copy.transform.SetPositionAndRotation(root.TransformPoint(basicArt.parent.InverseTransformPoint(basic.position)), root.rotation * basic.rotation);
                    Add("basic_" + sides, copy);
                    break;
                }
            }
        }

        /// <summary>
        /// P4 바닥 (2026-12-10 사용자): FloorArt 타일(12 × 12)을 모두 방 안 Floor_inside로 바꾼다. 방 밖 띠는 StripFloor가 basic_에 Floor_store를 깐다. 이름 · 순서는 그대로 (세이브 · 합치기는 이름을 안 봄).
        /// **바뀜** (2026-12-11 사용자 — 벽 밑 바닥은 Floor_half · Floor_half_curve): 벽 밑 줄(방 경계 안 1m) 타일 위에 반쪽 타일(어두운 반 = 바깥쪽)을 CurveLift만큼 띄워 walls 아래에 깐다.
        /// 모서리 칸 = Floor_half_curve, 나머지 = Floor_half. 위 벽 조각과 같은 이름 꼬리(`side_X` · Wall_curve 밑 2칸 + 모서리 칸 = `corner_XY`)로 묶어
        /// `OfficeHalfFloor_..` — SiteWalls.ShowOfficeWalls가 벽과 같이 켜고 끄고 옮긴다(바깥 벽에 붙어 벽이 없어진 변엔 안 깔림 · 옛 Floor_inside_curve 규칙과 같음).
        /// 바깥 벽에 붙어 모서리가 없어지면 옆 변 벽이 cap_X_Y로 바깥 벽까지 늘어나므로, 그 밑에도 Floor_half를 끝(칸 경계)까지 깐 `cap_X_Y` 묶음을 둔다 —
        /// ShowOfficeWalls가 cap 벽처럼 켜고 바깥 벽 쪽 끝을 둔 채 줄인다(반쪽 타일 무늬는 길이 방향으로 같아 줄여도 그대로). (2026-12-11 사용자 바닥 규칙 4)
        /// 타일은 피벗(fbx 원점 = 타일 가운데)을 칸 가운데에 맞춘다 — Floor_half_curve는 폭 1.03m라 피벗으로 맞추고, 한 변 가까이 실 같은 틈이 있어(밑 Floor_inside가 밝은 줄로 비침) 밑에 같은 방향 Floor_half를 깐다.
        /// </summary>
        static void P4FloorArt(Transform root, Transform walls, float half, Material material)
        {
            var art = root.Find("FloorArt");
            if (art == null) return;
            var inside = Load(P4Root, "Floor_inside");
            var edge = Load(P4Root, "Floor_half");
            var curve = Load(P4Root, "Floor_half_curve");
            var tiles = new List<Transform>();
            foreach (Transform t in art) tiles.Add(t);
            foreach (var old in tiles)
            {
                var r = old.GetComponentInChildren<Renderer>(true);
                if (r == null) continue;
                var b = MeshBounds(r);
                var local = root.InverseTransformPoint(b.center);
                bool Ring(float v) => Mathf.Abs(v) > half - 1f && Mathf.Abs(v) < half; // 벽 밑 줄
                bool NearCorner(float v) => Mathf.Abs(v) > half - 2f; // Wall_curve(1.65m) 밑
                char ns = local.z > 0f ? 'N' : 'S', ew = local.x > 0f ? 'E' : 'W';
                // 회전 0 = 어두운 반이 +z (fbx 측정). Floor_half_curve 회전 0 = 어두운 쪽 +z · +x
                if (Ring(local.x) && Ring(local.z))
                {
                    var yaw = ew == 'E' ? (ns == 'N' ? 0f : 90f) : (ns == 'S' ? 180f : 270f);
                    Lay(curve, yaw, "corner_" + ns + ew, CurveLift * 0.5f);
                    Lay(edge, yaw, "corner_" + ns + ew, CurveLift * 0.25f); // Floor_half_curve 한 변 가까이 실 같은 틈(fbx)이 있어 밑에 같은 방향 반쪽 타일을 깔아 같은 색이 비치게
                }
                else if (Ring(local.x) && Mathf.Abs(local.z) < half) Lay(edge, ew == 'E' ? 90f : 270f, NearCorner(local.z) ? "corner_" + ns + ew : "side_" + ew);
                else if (Ring(local.z) && Mathf.Abs(local.x) < half) Lay(edge, ns == 'N' ? 0f : 180f, NearCorner(local.x) ? "corner_" + ns + ew : "side_" + ns);
                // 늘림 벽 밑: 변 줄에서 Wall_curve 밑부터 칸 경계까지 (모서리 칸 · 방 밖 띠 칸 포함)
                if (Ring(local.z) && NearCorner(local.x) && Mathf.Abs(local.x) < half + 1f) Lay(edge, ns == 'N' ? 0f : 180f, "cap_" + ns + "_" + ew);
                if (Ring(local.x) && NearCorner(local.z) && Mathf.Abs(local.z) < half + 1f) Lay(edge, ew == 'E' ? 90f : 270f, "cap_" + ew + "_" + ns);
                var tile = PlaceTile(art, inside, 0f, b, material);
                tile.name = old.name;
                tile.transform.SetSiblingIndex(old.GetSiblingIndex());
                Object.DestroyImmediate(old.gameObject);

                void Lay(GameObject prefab, float yaw, string group, float lift = CurveLift)
                {
                    var piece = PlaceTile(walls, prefab, yaw, b, material);
                    piece.transform.position = new Vector3(b.center.x, piece.transform.position.y + lift, b.center.z);
                    Add("HalfFloor_" + group, piece);
                }
            }
            Merge(walls, P4MeshName, "Office", material); // → OfficeHalfFloor_side_X · corner_XY · cap_X_Y (OfficeFloor_로 시작하지 않아야 방과 같이 옮겨진다)
            groups.Clear();
        }

        const float CurveLift = 0.01f; // 반쪽 타일을 밑 평 타일 위로 (같은 높이면 깜빡임)

        /// <summary>
        /// 부지 모듈 바닥을 P4로 (2026-12-11 사용자): 모든 모듈 `FloorArt` 타일 → `Floor_store`. 배경(`Background/`) · 벽 있는 방(`Rooms` — 사무실 3곳 · 휴게실, 방 안 Floor_inside는 Office Walls 메뉴가 깜)은 뺀다.
        /// 타일 윗면을 FloorArt 로컬 0(옛 타일 가장 많은 윗면)에 맞춘다(옛 0.3m · P4 0.2m 두께). shortcut: `ModuleFloor` 칠하기 데이터는 옛 타일 그대로라 그 모듈에서 [다시 깔기]하면 옛 타일로 돌아간다 — 그때 이 메뉴를 다시 돌린다.
        /// </summary>
        [MenuItem("APC/Setup/P4 Floors (모듈 바닥 P4)")]
        static void BuildP4Floors()
        {
            var material = P4Material("Assets/Art/Materials/M_Prop.mat", "M_P4");
            var store = Load(P4Root, "Floor_store");
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Modules" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/Background/") || path.Contains("/Test/") || System.Array.FindIndex(Rooms, r => r.prefab == path) >= 0) continue;
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var art = root.transform.Find("FloorArt");
                    if (art == null) continue;
                    var tile = store;
                    var olds = new List<Transform>();
                    foreach (Transform t in art) olds.Add(t);
                    foreach (var old in olds)
                    {
                        var r = old.GetComponentInChildren<Renderer>(true);
                        if (r == null) continue;
                        var b = MeshBounds(r);
                        var go = PlaceTile(art, tile, 0f, b, material);
                        go.transform.position += Vector3.up * (art.position.y - MeshBounds(go.GetComponentInChildren<Renderer>()).max.y); // 윗면 = FloorArt 로컬 0 (가장 많은 옛 타일 윗면, ModuleFloorEditor.LevelMostCommonTop)
                        go.name = old.name;
                        go.transform.SetSiblingIndex(old.GetSiblingIndex());
                        Object.DestroyImmediate(old.gameObject);
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[OfficeWalls] {path} 바닥 {olds.Count}칸 ← {tile.name}");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }

        /// <summary>타일을 parent 아래 놓고 경계 상자를 target(월드)에 맞춘다 — 가운데 xz · 밑면 y. fbx마다 피벗이 달라 경계로 맞춘다.</summary>
        static GameObject PlaceTile(Transform parent, GameObject prefab, float yaw, Bounds target, Material material)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            var t = go.transform;
            t.rotation = parent.rotation * Quaternion.Euler(0f, yaw, 0f) * prefab.transform.localRotation;
            var b = MeshBounds(go.GetComponentInChildren<Renderer>());
            t.position += new Vector3(target.center.x - b.center.x, target.min.y - b.min.y, target.center.z - b.center.z);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = material;
            return go;
        }

        /// <summary>P4 재질 = 원본(M_Prop · M_OfficeWall) 복사 + 팔레트만 background_pallet. 없으면 만든다.</summary>
        static Material P4Material(string source, string name)
        {
            var path = $"Assets/Art/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(AssetDatabase.LoadAssetAtPath<Material>(source)) { name = name };
            // 그라데이션 끔 — 팔레트 u < 0.2 면을 베이지로 덮는데 P4 벽 면 u가 0.17이라 P4 색이 통째로 사라졌다 (2026-12-11 사용자 '색이 의도대로 안 나옴')
            material.SetFloat("_WallGradient", 0f);
            material.DisableKeyword("_WALL_GRADIENT");
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(P4Root + "background_pallet.png");
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>축 위치 → 구간 글자: 방 밖 띠(|v| &gt; half) · 가장자리 줄(half − 1 &lt; |v|, 벽 밑 타일 한 줄) · 안쪽 '0'.</summary>
        static string Zone(float v, float half, char bandNeg, char edgeNeg, char edgePos, char bandPos)
            => (v > half ? bandPos : v > half - 1f ? edgePos : v < -half ? bandNeg : v < -half + 1f ? edgeNeg : '0').ToString();

        static void Add(string group, GameObject piece)
        {
            if (!groups.TryGetValue(group, out var list)) groups[group] = list = new List<GameObject>();
            list.Add(piece);
        }

        /// <summary>묶음마다 조각 메시를 walls 로컬로 합쳐 `{MeshFolder}/{meshName}_{묶음}.asset`에 저장하고, 조각은 지운다. 모서리는 MeshCollider도.</summary>
        static void Merge(Transform walls, string meshName, string prefix, Material material)
        {
            if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder("Assets/Art/Model", "OfficeWalls");
            foreach (var (group, pieces) in groups)
            {
                var combine = new List<CombineInstance>();
                foreach (var piece in pieces)
                    foreach (var filter in piece.GetComponentsInChildren<MeshFilter>())
                        for (var sub = 0; sub < filter.sharedMesh.subMeshCount; sub++)
                            combine.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = sub, transform = walls.worldToLocalMatrix * filter.transform.localToWorldMatrix });
                var name = $"{meshName}_{group}";
                var path = $"{MeshFolder}/{name}.asset";
                // 있으면 그 메시에 다시 합쳐 GUID 유지 — 같은 메시를 쓰는 다른 방 프리팹 참조가 안 끊기게 (P4 방들이 한 벌, 2026-12-11).
                // CopySerialized로 덮으면 GPU 쪽 메시가 안 바뀌어 에디터 · Play가 옛 모양을 그렸다 (2026-12-11) — Mesh API로 다시 쓴다
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                var mesh = existing != null ? existing : new Mesh { name = name };
                mesh.Clear();
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.CombineMeshes(combine.ToArray(), true, true);
                mesh.RecalculateBounds();
                AddGradientHeights(mesh);
                if (existing != null) EditorUtility.SetDirty(mesh);
                else AssetDatabase.CreateAsset(mesh, path);

                var go = new GameObject(prefix + group, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(walls, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                if (group.StartsWith("corner_"))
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

        const string WallMaterialPath = "Assets/Art/Materials/M_OfficeWall.mat";
        // 벽 면 높이를 바깥 벽(wall_outside_L 면 0 ~ 7.39m)과 같은 비율로 늘린다 — 같은 전역 그라데이션(SiteWalls, 0 ~ 6.8m)으로 위아래 색이 같게 (2026-12-07 사용자) `임시`
        const float OuterFaceTop = 7.39f;
        const float FaceUvMax = 0.1f; // 벽 면 칸 너비 — u가 faceU ± 0.05 안인 면만 그라데이션 (옛 벽 면 u ≈ 0.05 · 문틀 0.17, P4는 반대)

        /// <summary>사무실 방 벽 재질 = M_Prop 복사본 + `_WALL_GRADIENT` (바깥 벽 M_Wall과 같은 안쪽 면 그라데이션, 2026-12-07 사용자). 없으면 만든다.</summary>
        static Material WallMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(WallMaterialPath);
            if (material != null) return material;
            material = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Prop.mat")) { name = "M_OfficeWall" };
            material.SetFloat("_WallGradient", 1f);
            material.EnableKeyword("_WALL_GRADIENT");
            AssetDatabase.CreateAsset(material, WallMaterialPath);
            return material;
        }

        /// <summary>
        /// 합친 벽 메시 uv1 = (바닥에서 잰 높이 × 바깥 벽 비율, 2 + 면 여부) — APC/Flat `_WALL_GRADIENT`의 합친 벽 형식.
        /// 면 여부 1 = 옆을 보는 벽 면(팔레트 u &lt; FaceUvMax)만, 윗면 · 문틀은 0 (원래 색). 양쪽 면 모두.
        /// </summary>
        static void AddGradientHeights(Mesh mesh)
        {
            var positions = mesh.vertices;
            var normals = mesh.normals;
            var uvs = mesh.uv;
            var top = mesh.bounds.max.y;
            var scale = OuterFaceTop / Mathf.Max(0.01f, top - FloorY);
            var heights = new List<Vector2>(positions.Length);
            for (var i = 0; i < positions.Length; i++)
            {
                var face = Mathf.Abs(normals[i].y) < 0.5f && Mathf.Abs(uvs[i].x - faceU) < FaceUvMax * 0.5f;
                heights.Add(new Vector2((positions[i].y - FloorY) * scale, face ? 3f : 2f));
            }
            mesh.SetUVs(1, heights);
        }

        static GameObject Load(string name) => Load(ModelRoot, name);

        static GameObject Load(string folder, string name)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(folder + name + ".fbx");
            if (go == null) throw new System.IO.FileNotFoundException(folder + name + ".fbx");
            return go;
        }

        static void BuildRoom(Transform walls, GameObject straight, GameObject curve, GameObject door, Material material, float half, float cellHalf, string label, float cornerYaw)
        {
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
                // cornerYaw: P4 Wall_curve는 둥근 쪽이 옛 모델과 반대 (2026-12-10 사용자 — 180° 돌려야 바깥이 둥긂)
                Add(Corners[i], Place(walls, curve, yaw + cornerYaw, turn * new Vector3(pivot, 0f, pivot), 1f, material));
                // 모서리 막기 = 합친 곡선 메시 그대로 MeshCollider (Merge). 상자 근사는 안 · 밖 구석에 파묻히거나 못 갔다 (2026-12-02 사용자)
            }

            var doorWidth = Measure(walls, door).size.x;
            Row(walls, straight, 0f, new Vector3(0f, 0f, line), Vector3.right, -end, end, size, material, "side_N");   // 뒤 (+z)
            Row(walls, straight, 90f, new Vector3(line, 0f, 0f), Vector3.forward, -end, end, size, material, "side_E"); // 오른쪽 (+x)
            Row(walls, straight, 90f, new Vector3(-line, 0f, 0f), Vector3.forward, -end, end, size, material, "side_W");
            Row(walls, straight, 0f, new Vector3(0f, 0f, -line), Vector3.right, -end, -doorWidth * 0.5f, size, material, "side_S"); // 앞 (−z) 문 양옆
            Row(walls, straight, 0f, new Vector3(0f, 0f, -line), Vector3.right, doorWidth * 0.5f, end, size, material, "side_S");

            // 늘림 조각 cap_{변}_{쪽}: 그 쪽 변이 바깥 벽에 닿아 꺼지면(SiteWalls.ShowOfficeWalls) 모서리 대신 바깥 벽 안쪽 면까지 잇는다. 처음엔 꺼 둠
            var reach = cellHalf - OuterWallHalfDepth + CapSink; // 바깥 벽은 칸 경계에 선다 — 방이 10m여도 칸 기준 // 끝면이 바깥 벽 안쪽 면과 같은 평면이면 깜빡임(z-fighting) — 벽 속으로 묻는다
            Row(walls, straight, 0f, new Vector3(0f, 0f, line), Vector3.right, end, reach, size, material, "cap_N_E");
            Row(walls, straight, 0f, new Vector3(0f, 0f, line), Vector3.right, -reach, -end, size, material, "cap_N_W");
            Row(walls, straight, 0f, new Vector3(0f, 0f, -line), Vector3.right, end, reach, size, material, "cap_S_E");
            Row(walls, straight, 0f, new Vector3(0f, 0f, -line), Vector3.right, -reach, -end, size, material, "cap_S_W");
            Row(walls, straight, 90f, new Vector3(line, 0f, 0f), Vector3.forward, end, reach, size, material, "cap_E_N");
            Row(walls, straight, 90f, new Vector3(line, 0f, 0f), Vector3.forward, -reach, -end, size, material, "cap_E_S");
            Row(walls, straight, 90f, new Vector3(-line, 0f, 0f), Vector3.forward, end, reach, size, material, "cap_W_N");
            Row(walls, straight, 90f, new Vector3(-line, 0f, 0f), Vector3.forward, -reach, -end, size, material, "cap_W_S");
            var doorPiece = Place(walls, door, 0f, new Vector3(0f, 0f, -line), 1f, material);
            Add("side_S_door", doorPiece); // 문은 따로 묶음 — 이름에 side_S가 있어 변과 같이 켜고 꺼지고 뚫린다 (SiteWalls.ShowOfficeWalls)

            var top = BoundsOf(walls, doorPiece).max.y;
            var text = BuildKit.BillboardLabel(walls, label, new Vector3(0f, top + 0.9f, -line), 10f);
            text.name = "RoomLabel";
            text.rectTransform.sizeDelta = new Vector2(8f, 2f);
            // 바닥 이름 글자(RoomFloorLabel)는 뺌 (2026-12-08 사용자)
        }

        /// <summary>from ~ to 구간을 직선 조각 하나를 길이만큼 늘여 채우고 구간 전체를 막는다.
        /// 한 조각 (2026-12-06 사용자): 1m 조각을 이으면 조각마다 막힌 끝면이 벽 속에 남아 컷아웃 구멍 안에 세로 줄로 보였다.</summary>
        static void Row(Transform walls, GameObject piece, float yaw, Vector3 lineCenter, Vector3 along, float from, float to, Vector3 pieceSize, Material material, string group)
        {
            var length = to - from;
            if (length <= 0.01f) return;
            Add(group, Place(walls, piece, yaw, lineCenter + along * ((from + to) * 0.5f), length / pieceSize.x, material));
            // 막기는 벽 두께만 — 방 밖 1m 띠 · 붙은 방 사이 틈은 걸어 다닌다 (M42-6 바뀜, 2026-12-08 사용자)
            var across = new Vector3(Mathf.Abs(along.z), 0f, Mathf.Abs(along.x));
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

        /// <summary>
        /// 메시 경계 상자(월드) = 메시 로컬 상자 8점을 변환으로 옮겨 감쌈. Renderer.bounds는 막 연 프리팹(LoadPrefabContents)에서 갱신이 늦어
        /// 첫 방(사장실) 바닥 타일이 엉뚱한 자리(y 19 · z +7)로 놓였다 (2026-12-11).
        /// </summary>
        static Bounds MeshBounds(Component c)
        {
            var filter = c.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return c.GetComponent<Renderer>().bounds;
            var local = filter.sharedMesh.bounds;
            var m = filter.transform.localToWorldMatrix;
            var b = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
            for (var i = 0; i < 8; i++)
                b.Encapsulate(m.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return b;
        }

        /// <summary>렌더러 경계 상자 (walls 로컬 기준 — 프리팹 루트가 원점이라 월드와 같다).</summary>
        static Bounds BoundsOf(Transform walls, GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            var b = MeshBounds(renderers[0]);
            foreach (var r in renderers) b.Encapsulate(MeshBounds(r));
            b.center = walls.InverseTransformPoint(b.center);
            return b;
        }
    }
}
