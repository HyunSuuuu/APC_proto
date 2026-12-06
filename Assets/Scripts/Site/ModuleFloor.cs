using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 모듈 바닥 타일 데이터 (M14-2). 모듈을 tileSize(2m) 칸으로 나눠 칸마다 타일 모델(`Art/Model/Prop` fbx)과 회전(90° 단위)을 둔다.
    /// 칠하기 · 다시 깔기는 에디터 인스펙터(ModuleFloorEditor)가 하고, 깔린 타일은 자식 `FloorArt` 아래 저장된다 (실행 중엔 타일 그림자만 끈다).
    /// 걷는 면 · 네비메시는 그대로 모듈 `Floor` 충돌체가 맡는다 (타일이 있으면 Floor 렌더러만 끈다).
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(SiteModule))]
    public sealed class ModuleFloor : MonoBehaviour
    {
        public const string ArtName = "FloorArt";

        [SerializeField, Min(0.1f), Tooltip("타일 한 변 (m). 모듈 칸 10m = 5 × 5장")] float tileSize = 2f;
        [SerializeField, Tooltip("칸마다 타일 (x + z × 가로). 비면 그 칸은 안 깔림")] GameObject[] tiles = new GameObject[0];
        [SerializeField, Tooltip("칸마다 회전 (0~3 × 90°)")] int[] turns = new int[0];

        public float TileSize => tileSize;

        // 평평한 타일 그림자는 안 보이는데 캐스케이드마다 다시 그려져 비싸다 (2026-11-24 프로파일: 타일 2000개)
        void Awake()
        {
            var art = transform.Find(ArtName);
            if (art == null) return;
            foreach (var r in art.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Combine(art, ArtName, null, made);
        }

        readonly System.Collections.Generic.List<Mesh> made = new();

        void OnDestroy()
        {
            foreach (var mesh in made) Destroy(mesh); // 런타임 메시는 GameObject와 함께 안 지워진다 (배경 다시 깔기 때 쌓임)
        }

        /// <summary>
        /// `root` 아래 머티리얼 하나짜리 메시를 머티리얼별로 한 메시로 합친다 (2026-11-26 바닥 타일, 2026-12-01 배경 장식). TycoonTest 모듈 64개 = 타일 렌더러 약 3000개 → 배치 1000+.
        /// 합친 메시는 `root` 자식(로컬 좌표)이라 모듈 재배치 · 팝 연출을 그대로 따라간다. 읽을 수 없는 메시(fbx Read/Write 꺼짐)는 그대로 둔다.
        /// `keepApart`가 참인 렌더러(벽 컷아웃 대상 등)는 그것끼리만 합치고, 합친 오브젝트 이름을 첫 원본 이름으로 둬 이름 검사(WallCutout)에 그대로 걸린다.
        /// 만든 메시는 `made`에, 합친 렌더러 · 끈 원본은 `mergedOut` · `sourcesOut`에 담는다 (둘 다 생략 가능).
        /// </summary>
        public static void Combine(Transform root, string prefix, System.Func<Transform, bool> keepApart, System.Collections.Generic.List<Mesh> made,
            System.Collections.Generic.List<Renderer> mergedOut = null, System.Collections.Generic.List<Renderer> sourcesOut = null)
        {
            var groups = new System.Collections.Generic.Dictionary<(Material, bool), System.Collections.Generic.List<CombineInstance>>();
            var sources = new System.Collections.Generic.Dictionary<(Material, bool), System.Collections.Generic.List<Renderer>>();
            var toRoot = root.worldToLocalMatrix;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) continue;
                var material = renderer.sharedMaterial;
                if (material == null) continue;
                var key = (material, keepApart != null && keepApart(filter.transform));
                if (!groups.TryGetValue(key, out var list))
                {
                    groups[key] = list = new();
                    sources[key] = new();
                }
                list.Add(new CombineInstance { mesh = mesh, transform = toRoot * filter.transform.localToWorldMatrix });
                sources[key].Add(renderer);
            }
            foreach (var pair in groups)
            {
                if (pair.Value.Count < 2) continue;
                var first = sources[pair.Key][0];
                var combined = new Mesh { name = pair.Key.Item2 ? first.name : $"{prefix}_{pair.Key.Item1.name}" };
                var vertices = 0;
                foreach (var instance in pair.Value) vertices += instance.mesh.vertexCount;
                if (vertices > 65000) combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                combined.CombineMeshes(pair.Value.ToArray(), true, true);
                combined.UploadMeshData(true); // CPU 사본 버림 — 합친 메시를 다시 읽는 코드 없음 (BakedShadows는 DrawRenderer, 최적화 2차 M1 2026-12-05)
                made?.Add(combined);
                var go = new GameObject(combined.name);
                go.layer = first.gameObject.layer;
                go.transform.SetParent(root, false);
                if (pair.Key.Item2 && !keepApart(go.transform) && first.transform.parent != null) go.name = first.transform.parent.name; // 부모 이름으로 걸렸던 것
                go.AddComponent<MeshFilter>().sharedMesh = combined;
                var merged = go.AddComponent<MeshRenderer>();
                merged.sharedMaterial = pair.Key.Item1;
                merged.shadowCastingMode = first.shadowCastingMode; // 바닥 타일은 Awake에서 이미 Off
                merged.receiveShadows = first.receiveShadows;
                foreach (var r in sources[pair.Key]) r.enabled = false;
                mergedOut?.Add(merged);
                sourcesOut?.AddRange(sources[pair.Key]);
            }
        }

        /// <summary>타일 칸 수 (x = 가로, y = 세로 = 로컬 z).</summary>
        public Vector2Int GridSize
        {
            get
            {
                var module = GetComponent<SiteModule>();
                return new Vector2Int(
                    Mathf.Max(1, Mathf.RoundToInt(module.Size.x * module.CellSize / tileSize)),
                    Mathf.Max(1, Mathf.RoundToInt(module.Size.y * module.CellSize / tileSize)));
            }
        }

        public GameObject GetTile(int x, int z)
        {
            var i = Index(x, z);
            return i < tiles.Length ? tiles[i] : null;
        }

        public int GetTurn(int x, int z)
        {
            var i = Index(x, z);
            return i < turns.Length ? turns[i] : 0;
        }

        public void Set(int x, int z, GameObject tile, int turn)
        {
            var count = GridSize.x * GridSize.y;
            if (tiles.Length != count) System.Array.Resize(ref tiles, count);
            if (turns.Length != count) System.Array.Resize(ref turns, count);
            var i = Index(x, z);
            tiles[i] = tile;
            turns[i] = ((turn % 4) + 4) % 4;
        }

        /// <summary>칸 가운데 (모듈 로컬, y = 0).</summary>
        public Vector3 CellCenter(int x, int z)
        {
            var grid = GridSize;
            return new Vector3((x - (grid.x - 1) * 0.5f) * tileSize, 0f, (z - (grid.y - 1) * 0.5f) * tileSize);
        }

        int Index(int x, int z) => x + z * GridSize.x;
    }
}
