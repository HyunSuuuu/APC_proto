using System.Collections.Generic;
using APC.Core;
using APC.Logistics;
using R3;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 부지 바깥 벽 (M14-2). 열린 칸과 열리지 않은 칸 · 부지 밖 사이 변에만 1m 조각을 이어 붙여 세우고, 꼭짓점에 기둥을 둔다.
    /// 카메라 쪽(화면 왼쪽 아래 · 오른쪽 아래) 맨 바깥 변은 낮은 벽, 나머지는 높은 벽. 하차 · 상차장 모듈의 주차장 쪽(모듈 로컬 −x) 변은 비운다 (트럭 출입) — 양 끝 조각 1개씩만 높은 벽 (2026-12-01).
    /// 해금(SiteGrid.OnUnlocked)마다 다시 세운다 — 칸 사이 벽이 사라지고 새 바깥 테두리에 생긴다. 허물어지는 연출은 나중에.
    /// 충돌체는 없다 (걷는 범위는 SiteGrid.IsWalkable · 네비메시가 정함).
    /// </summary>
    public sealed class SiteWalls : MonoBehaviour
    {
        static readonly Vector2Int[] Directions = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

        [SerializeField, Tooltip("앞(카메라 쪽) 벽 조각 1m (wall_s)")] GameObject lowWall;
        [SerializeField, Tooltip("뒤 벽 조각 1m (wall_l)")] GameObject highWall;
        [SerializeField, Tooltip("앞 꼭짓점 기둥 (pillar_s)")] GameObject lowPillar;
        [SerializeField, Tooltip("뒤 꼭짓점 기둥 (pillar_L)")] GameObject highPillar;
        [SerializeField, Tooltip("조각 재질 (M_Prop). 비우면 fbx 재질")] Material material;
        [SerializeField, Tooltip("벽 조각(wall_s · wall_l)만 쓰는 재질 (M_Wall, APC/Flat + _WALL_CUTOUT · _WALL_GRADIENT). 비우면 material")] Material wallMaterial;
        [SerializeField, Tooltip("벽 안쪽 면 아래 색 (2026-12-07 사용자: 옛 그라데이션 벽 가운데 높이 색 — 옛 아래 234 · 198 · 154)")] Color gradientBottom = new(238 / 255f, 219 / 255f, 183 / 255f);
        [SerializeField, Tooltip("벽 안쪽 면 위 색 (위쪽 갈색 띠는 항상 원래 색)")] Color gradientTop = new(242 / 255f, 235 / 255f, 204 / 255f);
        [SerializeField, Min(0f), Tooltip("이 높이(m, 조각 바닥부터) 아래는 전부 아래 색")] float gradientStart = 0f;
        [SerializeField, Min(0f), Tooltip("이 높이(m) 위는 전부 위 색, Start ~ End 사이는 높이에 비례해 섞음 (벽 면은 3.6955m까지)")] float gradientEnd = 3.4f;
        [SerializeField, Min(0.1f), Tooltip("벽 조각 길이 (m)")] float pieceLength = 1f;
        [SerializeField, Range(0.2f, 1f), Tooltip("앞(남 · 동) 낮은 벽 · 기둥 높이 배율 — 벽에 붙은 캐릭터 얼굴이 보이게 (wall_s 3.6m → 약 2m, 2026-12-01 `임시`)")] float lowHeightScale = 0.55f;
        [SerializeField, Tooltip("사무실 바깥 벽 창문 (window_outside, 폭 2m = 조각 2개). 비우면 창문 없음")] GameObject windowPrefab;
        [SerializeField, Tooltip("사무실 벽 한 변에서 창문이 시작하는 조각 번호 (0부터, 창문은 그 조각과 다음 조각 자리)")] int[] windowStarts = { 2, 6 };
        /// <summary>반투명 대상 하나 (벽 조각 렌더러 · WallFadeTarget 렌더러).</summary>
        sealed class Fade
        {
            public Material[] original;
            public float alpha = 1f;
            public bool hidden;   // 지금 플레이어를 가림
            public bool swapped;  // 반투명 재질로 바뀐 상태
            public bool whole;    // 반투명 대신 통째로 숨김 (사무실 Wall_L 방 벽)
            public Transform room; // whole: 같은 방(`Walls`) 벽은 하나로 본다 — 하나라도 가리면 다 숨김
        }

        readonly HashSet<Transform> hiddenRooms = new();

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int GradientBottomId = Shader.PropertyToID("_WallGradientBottom");
        static readonly int GradientTopId = Shader.PropertyToID("_WallGradientTop");
        static readonly int GradientStartId = Shader.PropertyToID("_WallGradientStart");
        static readonly int GradientEndId = Shader.PropertyToID("_WallGradientEnd");

        Transform root;

        /// <summary>벽 조각을 담는 `Walls` (BakedShadows가 벽 그림자를 따로 찍는다). 다시 지으면 바뀐다.</summary>
        public Transform Root => root;

        /// <summary>벽 조각 하나하나의 경계 상자 (배치 화면 벽 판정, ObjectPlacer). 조각은 합쳐져 없어질 수 있어 세울 때 재 둔다.</summary>
        public IReadOnlyList<Bounds> PieceBounds => pieceBounds;

        readonly List<Bounds> pieceBounds = new();
        readonly List<Mesh> made = new(); // 합친 메시 (런타임 메시는 GameObject와 같이 안 지워진다)

        readonly Dictionary<Renderer, Fade> fades = new();
        readonly List<Renderer> stale = new();
        MaterialPropertyBlock block;
        Transform player;
        float nextFadeCheck;

        void Start()
        {
            var grid = SiteGrid.Instance;
            if (grid == null || lowWall == null || highWall == null) return;
            ApplyGradient();
            Build();
            grid.OnUnlocked.Subscribe(_ => Build()).AddTo(this);
            grid.OnMoved.Subscribe(_ => Build()).AddTo(this); // 하차 모듈 이동 · 회전 → 트럭 쪽 벽 틈이 바뀜 (M20-3)
            Cameras.CameraRig.Quarter.Skip(1).Subscribe(_ => Build()).AddTo(this); // 시점 회전 → 화면 아래 두 변이 낮은 벽 (M38-1)
        }

        /// <summary>
        /// 그 변이 처음 시점(회전 0)으로 치면 어느 쪽인가 (M38-1). 카메라를 돌린 만큼 바깥 방향을 되돌려 가장 가까운 칸 방향을 고른다 —
        /// 이 값으로 앞(낮은 벽) · 뒤(컷아웃 제외)를 정하면 늘 화면 아래 두 변이 낮은 벽이다.
        /// </summary>
        static Vector2Int ViewDir(SiteGrid grid, Vector2Int d)
        {
            var back = Quaternion.Euler(0f, -Cameras.CameraRig.QuarterYaw, 0f) * (grid.CellCenter(d) - grid.CellCenter(Vector2Int.zero)).normalized;
            var best = d;
            var bestDot = float.MinValue;
            foreach (var c in Directions)
            {
                var dot = Vector3.Dot(back, (grid.CellCenter(c) - grid.CellCenter(Vector2Int.zero)).normalized);
                if (dot <= bestDot) continue;
                bestDot = dot;
                best = c;
            }
            return best;
        }

        void OnValidate() => ApplyGradient(); // 인스펙터에서 바꾸면 Play 중에도 바로 반영

        /// <summary>안쪽 면 그라데이션 값을 전역 셰이더 값으로 (WallCutout.hlsl _WALL_GRADIENT).</summary>
        void ApplyGradient()
        {
            // SetGlobalColor는 Material.SetColor와 달리 sRGB → 선형 변환을 안 한다 — 안 바꾸면 색이 밝고 흐리게 나옴 (2026-11-24 측정)
            var linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Shader.SetGlobalColor(GradientBottomId, linear ? gradientBottom.linear : gradientBottom);
            Shader.SetGlobalColor(GradientTopId, linear ? gradientTop.linear : gradientTop);
            Shader.SetGlobalFloat(GradientStartId, gradientStart);
            Shader.SetGlobalFloat(GradientEndId, gradientEnd);
        }

        void Build()
        {
            if (root != null) Destroy(root.gameObject);
            foreach (var mesh in made) Destroy(mesh);
            made.Clear();
            stale.Clear();
            foreach (var r in fades.Keys)
            {
                if (r == null || r.transform.IsChildOf(root)) stale.Add(r); // 옛 벽 조각 (주차장은 남김)
            }
            foreach (var r in stale) fades.Remove(r);
            root = new GameObject("Walls").transform;
            root.SetParent(transform, false);

            var grid = SiteGrid.Instance;
            var cellSize = GameManager.Instance.Database.Site.CellSize;
            var pieces = Mathf.Max(1, Mathf.RoundToInt(cellSize / pieceLength));
            var pillars = new Dictionary<Vector2Int, (Vector3 position, bool high)>();
            var backCorners = new HashSet<Vector2Int>(); // 북 · 서쪽 변(트럭 쪽 빈 변 포함)의 양 끝 — 이 자리 기둥은 컷아웃 제외

            foreach (var cell in grid.OpenedCells)
            {
                var center = grid.CellCenter(cell);
                foreach (var d in Directions)
                {
                    if (grid.IsCellOpen(cell + d)) continue;
                    var outward = (grid.CellCenter(cell + d) - center).normalized;
                    var middle = center + outward * (cellSize * 0.5f);
                    var along = new Vector3(-outward.z, 0f, outward.x);
                    var ends = new[] { middle - along * (cellSize * 0.5f), middle + along * (cellSize * 0.5f) };
                    var view = ViewDir(grid, d); // 시점 회전 기준 방향 (M38-1)
                    if (view != Vector2Int.up && view != Vector2Int.right) // 카메라 반대쪽(북 · 서)을 보는 변
                        foreach (var end in ends) backCorners.Add(PillarKey(end));
                    // 트럭 쪽 변: 가운데 P4 Exit(폭 ExitWidth) 자리만 비우고 높은 벽 (2026-12-11 사용자 — 옛 주차장 모델 10m · 기둥 대신)
                    var truck = IsTruckSide(grid.ModuleAt(cell), outward);

                    var high = truck || !IsFrontSide(view); // 화면 왼쪽 아래(남) · 오른쪽 아래(동) 바깥 벽은 낮은 벽 (2026-12-01, 모든 단계)
                    var prefab = high ? highWall : lowWall;
                    var yaw = Quaternion.LookRotation(outward);
                    // 창문(window_outside)은 8m짜리라 낮은 벽(남 · 동)에는 넣지 않는다 — wall_outside_S 조각으로 (2026-12-01 사용자)
                    var office = !truck && high && windowPrefab != null && IsOffice(grid.ModuleAt(cell));
                    var cutout = view != Vector2Int.down; // 북쪽(화면 위) 벽 · 창문은 컷아웃 안 함 (2026-12-02 사용자)
                    for (var i = 0; i < pieces; i++)
                    {
                        if (truck && Mathf.Abs((i + 0.5f) * pieceLength - cellSize * 0.5f) < ExitWidth * 0.5f) continue;
                        // 사무실 바깥 벽: 조각 2개 자리마다 창문 하나 (windowStarts, 2026-11-19)
                        if (office && i + 1 < pieces && System.Array.IndexOf(windowStarts, i) >= 0)
                        {
                            Place(windowPrefab, middle + along * ((i + 1f) * pieceLength - cellSize * 0.5f), yaw, material, cutout);
                            i++;
                            continue;
                        }
                        var position = middle + along * ((i + 0.5f) * pieceLength - cellSize * 0.5f);
                        Place(prefab, position, yaw, wallMaterial != null ? wallMaterial : material, cutout, !high);
                    }

                    foreach (var end in ends)
                    {
                        var key = PillarKey(end);
                        pillars[key] = (end, high || (pillars.TryGetValue(key, out var old) && old.high));
                    }
                }
            }

            foreach (var (key, pillar) in pillars)
            {
                var prefab = pillar.high ? highPillar : lowPillar;
                // 북 · 서쪽 변에 붙은 기둥(남서 · 북동 모서리 포함)은 플레이어를 안 가림 → 컷아웃 제외 (2026-12-01 사용자)
                if (prefab != null) Place(prefab, pillar.position, Quaternion.identity, material, !backCorners.Contains(key), !pillar.high);
            }

            // 북쪽을 보는 하차 · 상차장 주차장(WallFadeTarget — truck_parking · 기둥)도 컷아웃 제외. 모듈 이동 · 회전 때 다시 정한다 (2026-12-02 사용자)
            var north = Quaternion.Euler(0f, Cameras.CameraRig.QuarterYaw, 0f) * (grid.CellCenter(Vector2Int.down) - grid.CellCenter(Vector2Int.zero)).normalized; // 화면 위쪽 (M38-1)
            foreach (var target in WallFadeTarget.All)
            {
                var keep = IsTruckSide(target.GetComponentInParent<SiteModule>(), north);
                foreach (var r in target.Renderers)
                {
                    if (r == null) continue;
                    r.renderingLayerMask = keep ? r.renderingLayerMask | Visuals.WallCutout.KeepLayerBit : r.renderingLayerMask & ~Visuals.WallCutout.KeepLayerBit;
                    if (!keep) Visuals.WallCutout.Adopt(r); // 처음 스캔 때 제외였으면 컷아웃 재질이 아직 없다 — 회전으로 풀릴 때 바꿔 줌 (2026-12-07 사용자)
                }
            }
            MarkOfficeWalls(grid);

            pieceBounds.Clear();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>()) pieceBounds.Add(r.bounds);
            var fadeConfig = GameManager.Instance.Database.WallFade;
            if (fadeConfig == null || !fadeConfig.Enabled) Merge();
        }

        void OnDestroy()
        {
            foreach (var mesh in made) Destroy(mesh);
        }

        /// <summary>
        /// 벽 조각을 (원래 재질, 렌더링 레이어)별로 한 메시로 합치고 원본 조각은 지운다 (최적화 2차 D1, 2026-12-05 — 부지가 넓어지면 조각 수백 개 = 드로 수백 개).
        /// 컷아웃은 픽셀 위치로 정해 합쳐도 그대로다. 피벗 하나로 앞뒤를 정하는 기둥(컷아웃 대상 pillar_)만 따로 둔다.
        /// 벽 그라데이션은 조각 피벗에서 잰 높이 · 원래 노멀 y가 필요해 uv1에 담는다 (APC/Flat `_WALL_GRADIENT`).
        /// 반투명(WallFadeConfig)이 켜져 있으면 조각마다 재질을 바꿔야 해 안 합친다 — shortcut: 실행 중에 반투명을 켜면 합친 벽은 안 흐려진다, 다시 쓰게 되면 변 하나 단위로 합칠 것.
        /// </summary>
        void Merge()
        {
            var groups = new Dictionary<(Material material, uint layers), List<MeshRenderer>>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var cutout = (r.renderingLayerMask & Visuals.WallCutout.KeepLayerBit) == 0;
                if (cutout && Visuals.WallCutout.IsPillar(r.transform)) continue;
                if (!fades.TryGetValue(r, out var fade) || fade.original.Length != 1 || fade.original[0] == null) continue;
                if (!r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                var key = (fade.original[0], r.renderingLayerMask);
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new();
                list.Add(r);
            }

            var toRoot = root.worldToLocalMatrix;
            var heights = new List<Vector2>();
            foreach (var (key, list) in groups)
            {
                if (list.Count < 2) continue;
                var gradient = key.material.IsKeywordEnabled("_WALL_GRADIENT");
                var instances = new CombineInstance[list.Count];
                var vertices = 0;
                heights.Clear();
                for (var i = 0; i < list.Count; i++)
                {
                    var r = list[i];
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    var toWorld = r.localToWorldMatrix;
                    instances[i] = new CombineInstance { mesh = mesh, transform = toRoot * toWorld };
                    vertices += mesh.vertexCount;
                    if (!gradient) continue;
                    var pivot = r.transform.position.y;
                    var positions = mesh.vertices;
                    var normals = mesh.normals;
                    for (var v = 0; v < positions.Length; v++)
                        heights.Add(new Vector2(toWorld.MultiplyPoint3x4(positions[v]).y - pivot, 2f + normals[v].y));
                }
                var combined = new Mesh { name = $"wall_merged_{key.material.name}" };
                if (vertices > 65000) combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                combined.CombineMeshes(instances, true, true);
                if (gradient) combined.SetUVs(1, heights);
                combined.UploadMeshData(true);
                made.Add(combined);

                // 이름이 wall_로 시작 → 컷아웃이 늦게 켜져도 스캔이 찾는다
                var go = new GameObject(combined.name) { layer = list[0].gameObject.layer };
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = combined;
                var merged = go.AddComponent<MeshRenderer>();
                merged.sharedMaterial = key.material; // 컷아웃 전 재질 — 컷아웃이 꺼지면(OnDisable) 이 재질로 돌린다
                merged.renderingLayerMask = key.layers;
                merged.shadowCastingMode = list[0].shadowCastingMode;
                merged.receiveShadows = list[0].receiveShadows;
                if ((key.layers & Visuals.WallCutout.KeepLayerBit) == 0) Visuals.WallCutout.Adopt(merged);
                foreach (var r in list)
                {
                    fades.Remove(r);
                    Destroy(r.gameObject);
                }
            }
        }

        /// <summary>
        /// 사무실 방 벽 (M36-2 D2, OfficeWalls 메뉴) `OfficeWall_`. 여기선 열린 방과 그 벽 조각(뚫을 변 비트 · 모서리 곡선 충돌체)을 다시 모은다.
        /// **바뀜** (2026-12-07, M41-3 사용자): 방 안 · 밖 모두 플레이어를 가리는 변만 컷아웃 — 낮은 벽 · 방별 비교 삭제.
        /// </summary>
        void MarkOfficeWalls(SiteGrid grid)
        {
            officeRooms.Clear();
            var gone = new List<Transform>();
            foreach (var t in officeBase.Keys) if (t == null) gone.Add(t);
            foreach (var t in gone) officeBase.Remove(t); // 지워진 모듈의 조각
            foreach (var cell in grid.OpenedCells)
            {
                var module = grid.ModuleAt(cell);
                var walls = IsOffice(module) ? module.transform.Find("Walls") : null;
                if (walls == null || officeRooms.FindIndex(r => r.module == module) >= 0) continue;
                var pieces = new List<(Renderer, Collider, int)>();
                foreach (Transform child in walls)
                {
                    if (!child.name.StartsWith("OfficeWall_", System.StringComparison.Ordinal) || !child.TryGetComponent<Renderer>(out var r)) continue;
                    var group = child.name.Substring("OfficeWall_".Length);
                    var curve = group.StartsWith("corner_", System.StringComparison.Ordinal) ? walls.Find("CornerCollider_" + group)?.GetComponent<Collider>() : null;
                    pieces.Add((r, curve, PieceBits(child.name)));
                }
                officeRooms.Add((module, walls, grid.WorldToCell(module.transform.position), pieces));
            }
            officeCuts = new int[officeRooms.Count];
            UpdateOfficeWalls(true);
        }

        static readonly (char side, Vector3 local)[] OfficeSides = { ('N', Vector3.forward), ('E', Vector3.right), ('S', Vector3.back), ('W', Vector3.left) };

        readonly List<(SiteModule module, Transform walls, Vector2Int cell, List<(Renderer r, Collider curve, int bits)> pieces)> officeRooms = new();
        int[] officeCuts = System.Array.Empty<int>(); // 마지막으로 적용한 컷 비트 — 바뀐 방만 다시 켠다
        CharacterController playerBody;
        const int OfficeBodySamples = 4; // 몸을 발 ~ 머리로 나눈 점 수 — 이 중 반 이상(2점) 가리면 뚫음 (2026-12-07 사용자 '반 이상 가리면') `임시`

        /// <summary>
        /// 매 프레임 방마다 뚫을 변을 정하고, 바뀐 방만 적용한다 (force = 벽을 다시 세운 뒤 전부). 방 안 · 밖 같음.
        /// 카메라 → 플레이어 몸 점(발 ~ 머리 OfficeBodySamples개) 선분이 실제 벽 조각에 닿는지 본다 — 반 이상 점이 가려질 때만 닿은 조각의 변을 뚫는다.
        /// **바뀜** (2026-12-07 사용자 — 커브벽이 안 가리는데 뚫림): 옛 판정은 칸 테두리 직선을 양 끝 1.5m씩 늘려 몸 가운데 한 점만 봐서,
        /// 둥근 모서리의 빈 자리 · 방 밖 연장선도 벽으로 쳤다. 이제 곧은 조각 = 렌더러 경계 상자, 모서리 = 곡선 충돌체(OfficeCurveHit).
        /// </summary>
        void UpdateOfficeWalls(bool force)
        {
            if (officeRooms.Count == 0) return;
            if (player == null && (force || Time.frameCount % 30 == 0))
            {
                var mover = FindFirstObjectByType<Characters.PlayerMover>();
                if (mover != null) { player = mover.transform; playerBody = mover.GetComponent<CharacterController>(); }
            }
            var cuts = new int[officeRooms.Count];
            var cam = Camera.main;
            // 플레이어가 없어도 바깥 벽 규칙(ShowOfficeWalls)은 세울 때 적용해야 한다 — 컷 없이 진행
            if (player != null && cam != null)
            {
                var from = cam.transform.position;
                var feet = playerBody != null ? player.TransformPoint(playerBody.center) - Vector3.up * (playerBody.height * 0.5f) : player.position;
                var height = playerBody != null ? playerBody.height : 2f;
                var hidden = 0;
                for (var k = 0; k < OfficeBodySamples; k++)
                {
                    var to = feet + Vector3.up * (height * (k + 0.5f) / OfficeBodySamples);
                    var dir = to - from;
                    var length = dir.magnitude;
                    var ray = new Ray(from, dir / length);
                    var blocked = false;
                    for (var i = 0; i < officeRooms.Count; i++)
                    {
                        if (officeRooms[i].walls == null) continue; // 다시 세우기 전에 지워진 방
                        foreach (var (r, curve, bits) in officeRooms[i].pieces)
                        {
                            if (r == null || !r.gameObject.activeInHierarchy) continue; // 바깥 벽 쪽이라 꺼진 조각
                            if (!r.bounds.IntersectRay(ray, out var distance) || distance > length) continue;
                            if (curve != null && !OfficeCurveHit(r.transform, curve, from, to)) continue;
                            cuts[i] |= bits;
                            blocked = true;
                        }
                    }
                    if (blocked) hidden++;
                }
                if (hidden * 2 < OfficeBodySamples) System.Array.Clear(cuts, 0, cuts.Length); // 반 못 미치게 가리면 안 뚫음
                else LinkTouchingSides(cuts);
            }
            for (var i = 0; i < officeRooms.Count; i++)
            {
                if (officeRooms[i].walls == null || (!force && officeCuts[i] == cuts[i])) continue;
                officeCuts[i] = cuts[i];
                ShowOfficeWalls(SiteGrid.Instance, officeRooms[i].module, officeRooms[i].walls, cuts[i]);
            }
        }

        /// <summary>붙은 방의 맞닿은 두 변은 한 벽으로 본다 — 한쪽 변을 뚫으면 옆 방의 마주 보는 변도 뚫는다 (2026-12-07 사용자).</summary>
        void LinkTouchingSides(int[] cuts)
        {
            var grid = SiteGrid.Instance;
            if (grid == null) return;
            var cellSize = GameManager.Instance.Database.Site.CellSize;
            var linked = (int[])cuts.Clone(); // 원래 컷만 보고 옮김 — 옮긴 것이 다시 번지지 않게
            for (var i = 0; i < officeRooms.Count; i++)
                for (var s = 0; s < OfficeSides.Length; s++)
                {
                    if ((cuts[i] & (1 << s)) == 0) continue;
                    var d = officeRooms[i].module.transform.TransformDirection(OfficeSides[s].local);
                    var next = grid.WorldToCell(grid.CellCenter(officeRooms[i].cell) + d * cellSize);
                    var j = officeRooms.FindIndex(r => r.walls != null && r.cell == next);
                    if (j < 0) continue;
                    for (var t = 0; t < OfficeSides.Length; t++)
                        if (Vector3.Dot(officeRooms[j].module.transform.TransformDirection(OfficeSides[t].local), -d) > 0.5f) linked[j] |= 1 << t;
                }
            System.Array.Copy(linked, cuts, cuts.Length);
        }

        /// <summary>
        /// 선분이 모서리 곡선 벽에 닿는가. 모서리 막기 `CornerCollider_`는 같은 곡선 메시를 바닥 기준 위로 줄여(높이 3m) 놓은 것이라,
        /// 보이는 메시 로컬 좌표 그대로 충돌체 공간으로 옮겨 쏘면 보이는 벽(위 3.46m)에 닿는지와 같다.
        /// </summary>
        static bool OfficeCurveHit(Transform visual, Collider curve, Vector3 from, Vector3 to)
        {
            var a = curve.transform.TransformPoint(visual.InverseTransformPoint(from));
            var b = curve.transform.TransformPoint(visual.InverseTransformPoint(to));
            var d = b - a;
            return curve.Raycast(new Ray(a, d), out _, d.magnitude);
        }

        /// <summary>조각 이름 꼬리로 속한 변 비트 (cap_X_Y = X, corner_XY = X | Y, side_X = X, 아니면 0). 이름 규칙은 OfficeWalls 메뉴.</summary>
        static int PieceBits(string name)
        {
            int i;
            if ((i = name.IndexOf("cap_", System.StringComparison.Ordinal)) >= 0) return OfficeSideBit(name[i + 4]);
            if ((i = name.IndexOf("corner_", System.StringComparison.Ordinal)) >= 0) return OfficeSideBit(name[i + 7]) | OfficeSideBit(name[i + 8]);
            if ((i = name.IndexOf("side_", System.StringComparison.Ordinal)) >= 0) return OfficeSideBit(name[i + 5]);
            return 0;
        }

        static int OfficeSideBit(char side)
        {
            for (var s = 0; s < OfficeSides.Length; s++)
                if (OfficeSides[s].side == side) return 1 << s;
            return 0;
        }

        /// <summary>
        /// 사무실 방 변이 바깥 벽(열리지 않은 칸 쪽)에 닿으면 그 변 · 양 모서리를 끄고 바깥 벽만 남긴다. 옆 변은 꺼 둔 늘림 조각 `cap_{변}_{쪽}`을 켜
        /// 바깥 벽 안쪽 면까지 잇는다 (2026-12-02 사용자). 이름 규칙(side_X · corner_XY · cap_X_Y, 막기도 같은 이름 꼬리)은 OfficeWalls 메뉴가 만든다.
        /// **바뀜** (2026-12-09 사용자 — 방 안 늘 8 × 8): 그때 방이 바깥 벽 쪽으로 1줄 늘어나는 만큼 벽 전체(막기 · 모서리 충돌체 · 방 이름 포함)를
        /// 바깥 벽 쪽으로 OfficeShift 옮겨 반대쪽 변이 1줄 안으로 들어오게 한다. cap은 끝이 바깥 벽에 그대로 닿게 그만큼 줄인다. 바닥은 구역마다 방 안 · 밖으로 켠다.
        /// cut (M41-3, 비트 = OfficeSides 순서): 그 변 · cap · 닿은 모서리 조각을 `WallCutout.Force`로 플레이어 구멍을 뚫는다(나머지는 안 뚫음).
        /// </summary>
        void ShowOfficeWalls(SiteGrid grid, SiteModule module, Transform walls, int cut)
        {
            var cellSize = GameManager.Instance.Database.Site.CellSize;
            var cell = grid.WorldToCell(module.transform.position);
            var outer = new HashSet<char>();
            foreach (var (side, local) in OfficeSides)
                if (!grid.IsCellOpen(grid.WorldToCell(grid.CellCenter(cell) + module.transform.TransformDirection(local) * cellSize))) outer.Add(side);
            var shift = Vector3.zero; // 방이 옮겨 가는 쪽 (walls 로컬). 마주 보는 두 변이 다 바깥 벽이면 그 축은 그대로 — 1칸 폭 부지는 없음
            foreach (var (side, local) in OfficeSides)
                if (outer.Contains(side) && !outer.Contains(OppositeSide(side))) shift += local * OfficeShift;
            // 방 안 오브젝트도 같이 옮겨 8 × 8 배치 그대로 (2026-12-09 사용자) — 세이브는 Content 기준이라 옮기기 전 자리로 남는다
            var content = module.transform.Find("Content");
            if (content != null) PlaceShifted(content, content.parent.InverseTransformVector(walls.TransformVector(shift)));
            foreach (Transform child in walls)
            {
                var name = child.name;
                var bits = PieceBits(name); // 이 조각이 속한 변
                int i;
                bool show;
                if (!name.StartsWith("OfficeFloor_", System.StringComparison.Ordinal)) PlaceShifted(child, shift);
                if ((i = name.IndexOf("floor_", System.StringComparison.Ordinal)) >= 0) show = InRoom(name, i + 6, outer); // 바닥 구역 (OfficeWalls.StripFloor 이름)
                else if ((i = name.IndexOf("basic_", System.StringComparison.Ordinal)) >= 0) show = !InRoom(name, i + 6, outer); // 그 반대 = 공장 바닥 floor_basic
                else if ((i = name.IndexOf("cap_", System.StringComparison.Ordinal)) >= 0) show = !outer.Contains(name[i + 4]) && outer.Contains(name[i + 6]);
                else if ((i = name.IndexOf("corner_", System.StringComparison.Ordinal)) >= 0) show = !outer.Contains(name[i + 7]) && !outer.Contains(name[i + 8]);
                else if ((i = name.IndexOf("side_", System.StringComparison.Ordinal)) >= 0) show = !outer.Contains(name[i + 5]);
                else continue;
                child.gameObject.SetActive(show);
                if (show && name.StartsWith("OfficeWall_", System.StringComparison.Ordinal))
                {
                    var hole = (cut & bits) != 0;
                    foreach (var r in child.GetComponentsInChildren<Renderer>()) Visuals.WallCutout.Force(r, hole);
                }
            }
        }

        const float OfficeShift = 1f; // 바닥 타일 한 줄 (m) — 방이 바깥 벽까지 늘어나며 더 보이는 줄 수 (벽 안쪽 면 4.3 → 바깥 벽 안쪽 면 5.65m)
        readonly Dictionary<Transform, (Vector3 position, Vector3 scale)> officeBase = new(); // 옮기기 전 자리 — ShowOfficeWalls가 컷이 바뀔 때마다 불려 누적되지 않게

        static char OppositeSide(char side) => side switch { 'N' => 'S', 'S' => 'N', 'E' => 'W', _ => 'E' };

        /// <summary>
        /// 바닥 구역 `{x}{z}`(OfficeWalls.Zone 글자)이 방 안인가. 안쪽 '0'은 늘, 가장자리 줄(L · R · D · U = 서 · 동 · 남 · 북)은 그 변이 안으로 들어오지 않았으면,
        /// 띠(W · E · S · N, 방 밖 1m)는 그 변이 바깥 벽이라 방이 이어질 때만.
        /// </summary>
        static bool InRoom(string name, int at, HashSet<char> outer)
        {
            for (var k = at; k < at + 2 && k < name.Length; k++)
            {
                var c = name[k];
                if (c == '0') continue;
                var edge = c switch { 'L' => 'W', 'R' => 'E', 'D' => 'S', 'U' => 'N', _ => '\0' };
                var inside = edge == '\0' ? outer.Contains(c) : !(outer.Contains(OppositeSide(edge)) && !outer.Contains(edge));
                if (!inside) return false;
            }
            return true;
        }

        /// <summary>
        /// 벽 조각을 처음 자리에서 shift만큼 옮긴다. 켜질 cap(`cap_X_Y`, Y = 바깥 벽 쪽)은 바깥 벽 쪽 끝을 그대로 두고 옮긴 만큼 줄인다
        /// — 조각 · 막기 모두 회전 없이 walls 로컬에 놓여 있어 축 하나만 늘이면 된다 (OfficeWalls 메뉴).
        /// </summary>
        void PlaceShifted(Transform t, Vector3 shift)
        {
            if (!officeBase.TryGetValue(t, out var start)) officeBase[t] = start = (t.localPosition, t.localScale);
            var position = start.position + shift;
            var scale = start.scale;
            int i;
            if ((i = t.name.IndexOf("cap_", System.StringComparison.Ordinal)) >= 0 && i + 6 < t.name.Length)
            {
                var toward = OfficeSides[System.Array.FindIndex(OfficeSides, s => s.side == t.name[i + 6])].local; // 바깥 벽 쪽
                var axis = Mathf.Abs(toward.x) > 0.5f ? 0 : 2;
                var move = shift[axis] * toward[axis]; // 바깥 벽 쪽으로 옮긴 길이 (0이면 그대로)
                if (move > 0.001f && TryExtent(t, start, axis, out var min, out var max) && max - min > move)
                {
                    var near = (toward[axis] > 0f ? min : max) + shift[axis]; // 방 쪽 끝 (옮긴 뒤)
                    var f = (max - min - move) / (max - min);
                    position[axis] = near + (start.position[axis] + shift[axis] - near) * f;
                    scale[axis] = start.scale[axis] * f;
                }
            }
            t.localPosition = position;
            t.localScale = scale;
        }

        /// <summary>처음 자리 기준 조각의 axis 범위 (walls 로컬). 메시 또는 막기 상자.</summary>
        static bool TryExtent(Transform t, (Vector3 position, Vector3 scale) start, int axis, out float min, out float max)
        {
            Bounds local;
            if (t.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null) local = filter.sharedMesh.bounds;
            else if (t.TryGetComponent<BoxCollider>(out var box)) local = new Bounds(box.center, box.size);
            else { min = max = 0f; return false; }
            var a = start.position[axis] + start.scale[axis] * local.min[axis];
            var b = start.position[axis] + start.scale[axis] * local.max[axis];
            min = Mathf.Min(a, b);
            max = Mathf.Max(a, b);
            return true;
        }

        static Vector2Int PillarKey(Vector3 end) => new(Mathf.RoundToInt(end.x * 10f), Mathf.RoundToInt(end.z * 10f));

        /// <summary>
        /// 카메라 쪽 변인가 (카메라 yaw −45° → 화면 왼쪽 아래 = 남쪽 행 +1, 오른쪽 아래 = 동쪽 열 +1. 칸 좌표 y = 행, x = 열).
        /// **바뀜** (2026-12-01 사용자): 지금 열린 구역의 남 · 동쪽 바깥 벽은 단계와 상관없이 낮은 벽 — 옛 규칙(더 나가면 잠긴 부지 칸이 없을 때만)은
        /// 1단계부터 캐릭터를 가렸다 (옛 2026-11-26 피드백 '하차장 열기 전 사무실 아래 벽은 높게'를 대체).
        /// </summary>
        static bool IsFrontSide(Vector2Int d) => d == Vector2Int.up || d == Vector2Int.right;

        /// <summary>사무실 모듈인가 (계약 PC = 책상이 있는 모듈).</summary>
        static bool IsOffice(SiteModule module) => module != null && module.GetComponentInChildren<Contracts.ContractPC>(true) != null;

        /// <summary>하차 · 상차장 모듈의 주차장 쪽 (모듈 로컬 −x, SiteLayout 회전 규칙).</summary>
        static bool IsTruckSide(SiteModule module, Vector3 outward)
        {
            if (module == null) return false;
            var isLot = module.GetComponentInChildren<InboundBay>(true) != null || module.GetComponentInChildren<OutboundBay>(true) != null;
            return isLot && Vector3.Dot(module.transform.rotation * Vector3.left, outward) > 0.7f;
        }

        void Place(GameObject prefab, Vector3 position, Quaternion yaw) => Place(prefab, position, yaw, material);

        void Place(GameObject prefab, Vector3 position, Quaternion yaw, Material pieceMaterial, bool cutout = true, bool low = false)
        {
            var piece = Instantiate(prefab, position, yaw * prefab.transform.rotation, root);
            if (prefab == lowWall || prefab == highWall) CenterOn(piece.transform, position); // Wall_L 피벗이 조각 가운데가 아님 (길이 −0.384 ~ 0.616, 2026-12-11)
            if (low) ScaleAlong(piece.transform, Vector3.up, lowHeightScale); // low = 변 기준 — 낮은 · 높은 벽(기둥)이 같은 Wall_L(Pillar)이라 프리팹으로 못 가름 (2026-12-11)
            // 기둥 옆면(반 폭 0.6)이 바깥 벽까지 이은 사무실 벽(Wall 두께 0.6) 옆면과 같은 평면 → z-fighting. 가로 · 세로만 조금 키워 뗀다 (2026-12-02 사용자)
            if (prefab == lowPillar || prefab == highPillar)
            {
                ScaleAlong(piece.transform, Vector3.right, PillarGrow);
                ScaleAlong(piece.transform, Vector3.forward, PillarGrow);
            }
            // 창문 몸통 두께 0.6m < 벽(wall_l) 0.7m → 벽 끝면(팔레트 연두 칸)이 이음매에 세로 줄로 보였다. 두께를 벽에 맞춘다 (2026-12-02 사용자)
            if (prefab == windowPrefab)
            {
                ScaleAlong(piece.transform, yaw * Vector3.forward, WallDepth / WindowDepth);
                piece.transform.position += yaw * Vector3.forward * WindowInset; // 몸통 중심을 벽 선에 (안 맞으면 안쪽 이음매에 벽 끝면이 1~2mm 보임)
            }
            SinkBelowFloor(piece.transform);
            foreach (var r in piece.GetComponentsInChildren<Renderer>())
            {
                if (pieceMaterial != null)
                {
                    var shared = new Material[r.sharedMaterials.Length];
                    for (var i = 0; i < shared.Length; i++) shared[i] = pieceMaterial;
                    r.sharedMaterials = shared;
                }
                fades[r] = new Fade { original = r.sharedMaterials };
                if (!cutout) r.renderingLayerMask |= Visuals.WallCutout.KeepLayerBit; // 스캔도 건너뛰고, 처음부터 컷아웃 셰이더인 M_Wall도 안 뚫림
                if (cutout) Visuals.WallCutout.Adopt(r); // 바로 컷아웃 재질로 — 해금 프레임 스캔이 벽을 다시 찾지 않게 (2026-11-30)
            }
        }

        const float ExitWidth = 6f; // 하차 · 상차장 P4 Exit 폭 (MCP 측정 2026-12-11)

        /// <summary>조각 경계 상자 가운데(xz)를 position에.</summary>
        static void CenterOn(Transform t, Vector3 position)
        {
            var b = t.GetComponentInChildren<Renderer>().bounds;
            t.position += new Vector3(position.x - b.center.x, 0f, position.z - b.center.z);
        }

        const float WallDepth = 0.7f, WindowDepth = 0.6f; // wall_l · window_outside 메시 두께 (MCP 측정 2026-12-02)
        const float WindowInset = 0.0018f; // 늘린 창문 몸통 중심이 벽 선보다 안쪽으로 1.8mm 치우침 → 바깥으로 옮기면 몸통 면 ±0.35 = 벽 (MCP 측정 2026-12-02)
        const float PillarGrow = 1.01f; // 기둥 가로 · 세로 배율 (1.2m → 1.212m)
        const float FloorTop = -0.04f; // 바닥 타일 윗면 −0.02 (ModuleFloorEditor.ArtY, 2026-12-02) 조금 아래

        /// <summary>
        /// 벽 · 창문 · 기둥 밑면(y 0)을 바닥 타일 윗면 아래까지 늘인다 (윗면 높이는 그대로).
        /// 밑면이 바닥보다 0.4m 떠 있어 그 틈으로 건너편 바닥 타일 가장자리가 보였다 — 밤엔 안쪽 빛이 밖으로, 아침 · 파산엔 바깥 빛이 안으로 새는 줄 (2026-12-02 사용자).
        /// </summary>
        static void SinkBelowFloor(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var height = bounds.max.y - bounds.min.y;
            if (bounds.min.y <= FloorTop || height <= 0f) return;
            var add = bounds.min.y - FloorTop;
            ScaleAlong(t, Vector3.up, (height + add) / height);
            t.position += Vector3.down * add;
        }

        /// <summary>월드 축 axis에 가장 가까운 로컬 축만 factor배 (fbx는 x −90°로 들어와 로컬 z가 위).</summary>
        static void ScaleAlong(Transform t, Vector3 axis, float factor)
        {
            var up = t.InverseTransformDirection(axis);
            var scale = t.localScale;
            var ax = Mathf.Abs(up.x);
            var ay = Mathf.Abs(up.y);
            var az = Mathf.Abs(up.z);
            if (ax >= ay && ax >= az) scale.x *= factor;
            else if (ay >= az) scale.y *= factor;
            else scale.z *= factor;
            t.localScale = scale;
        }

        /// <summary>
        /// 카메라 기준으로 플레이어를 가린 벽 조각 · 주차장(WallFadeTarget)을 부드럽게 반투명하게 (2026-11-19, 값은 WallFadeConfig).
        /// `CheckInterval`마다 가림을 다시 재고(카메라 → 플레이어 확인 높이 선이 경계 상자를 지나면 가림), 알파는 매 프레임 목표로 움직인다.
        /// 흐려지기 시작하면 반투명 재질로 바꾸고 MaterialPropertyBlock 알파를 보간, 다 돌아오면 원래 재질 · 블록을 되돌린다.
        /// </summary>
        void LateUpdate()
        {
            UpdateOfficeWalls(false);
            var config = GameManager.Instance != null ? GameManager.Instance.Database.WallFade : null;
            var on = config != null && config.Enabled;
            if (!on && fadesSettled) return; // 반투명이 꺼져 있고 되돌릴 것도 없다 (최적화 2차 4.6)
            var cam = Camera.main;
            if (on && cam != null && Time.unscaledTime >= nextFadeCheck)
            {
                nextFadeCheck = Time.unscaledTime + config.CheckInterval;
                if (player == null)
                {
                    var mover = FindFirstObjectByType<Characters.PlayerMover>();
                    if (mover != null) player = mover.transform;
                }
                foreach (var target in WallFadeTarget.All)
                {
                    foreach (var r in target.Renderers)
                    {
                        if (r != null && !fades.ContainsKey(r)) fades[r] = new Fade { original = r.sharedMaterials };
                    }
                }
                if (player != null) CheckOcclusion(config, cam.transform.position);
            }

            var dt = Time.unscaledDeltaTime;
            stale.Clear();
            var settled = true;
            foreach (var pair in fades)
            {
                var r = pair.Key;
                var fade = pair.Value;
                if (r == null)
                {
                    stale.Add(r);
                    continue;
                }
                var hidden = on && fade.hidden;
                if (hidden) settled = false;
                if (fade.whole)
                {
                    r.forceRenderingOff = hidden;
                    continue;
                }
                var goal = hidden ? config.FadedAlpha : 1f;
                if (Mathf.Approximately(fade.alpha, goal) && fade.swapped == hidden) continue;
                settled = false;

                var duration = config == null ? 0.01f : hidden ? config.FadeOutDuration : config.FadeInDuration;
                var speed = (1f - (config != null ? config.FadedAlpha : 0f)) / Mathf.Max(0.01f, duration);
                fade.alpha = Mathf.MoveTowards(fade.alpha, goal, speed * dt);
                Apply(r, fade, config);
            }
            foreach (var r in stale) fades.Remove(r);
            fadesSettled = settled;
        }

        bool fadesSettled;

        void CheckOcclusion(Data.WallFadeConfig config, Vector3 from)
        {
            var heights = config.CheckHeights;
            var margin = new Vector3(config.HorizontalMargin, config.VerticalMargin, config.HorizontalMargin) * 2f;
            foreach (var pair in fades)
            {
                var r = pair.Key;
                if (r == null) continue;
                var bounds = r.bounds;
                bounds.Expand(margin);
                var hide = false;
                for (var i = 0; i < heights.Length && !hide; i++) hide = Blocks(bounds, from, player.position + Vector3.up * heights[i], config.IgnoreNear);
                // 통째로 숨기는 벽: 플레이어보다 북 · 서쪽(중심 x 작음 · z 큼)이면 안 가림 (2026-12-02 사용자)
                if (pair.Value.whole) hide &= r.bounds.center.x >= player.position.x && r.bounds.center.z <= player.position.z;
                pair.Value.hidden = hide;
            }
            // 사무실 방 벽은 하나로: 한 조각이라도 가리면 그 방 벽 전부 숨김 (방 안에서 조각마다 따로 사라지던 것, 2026-12-02 사용자)
            hiddenRooms.Clear();
            foreach (var fade in fades.Values)
                if (fade.whole && fade.hidden && fade.room != null) hiddenRooms.Add(fade.room);
            foreach (var fade in fades.Values)
                if (fade.whole) fade.hidden = fade.room != null && hiddenRooms.Contains(fade.room);
        }

        void Apply(Renderer r, Fade fade, Data.WallFadeConfig config)
        {
            var opaque = fade.alpha >= 0.999f;
            if (opaque)
            {
                if (!fade.swapped) return;
                r.sharedMaterials = fade.original;
                r.SetPropertyBlock(null);
                fade.swapped = false;
                fade.alpha = 1f;
                return;
            }
            if (!fade.swapped && config != null)
            {
                var mats = new Material[fade.original.Length];
                for (var i = 0; i < mats.Length; i++) mats[i] = config.FadeMaterial;
                r.sharedMaterials = mats;
                fade.swapped = true;
            }
            if (config == null) return;
            block ??= new MaterialPropertyBlock();
            var color = config.FadeMaterial.GetColor(BaseColorId);
            color.a = fade.alpha;
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, color);
            r.SetPropertyBlock(block);
        }

        static bool Blocks(Bounds bounds, Vector3 from, Vector3 to, float ignoreNear)
        {
            var dir = to - from;
            var length = dir.magnitude;
            if (length < 0.01f) return false;
            return bounds.IntersectRay(new Ray(from, dir / length), out var distance) && distance < length - ignoreNear;
        }
    }
}
