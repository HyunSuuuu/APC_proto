using System.Collections.Generic;
using APC.Controls;
using APC.Core;
using APC.Logistics;
using APC.Staff;
using APC.UI;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace APC.Site
{
    /// <summary>
    /// 알바 발사대 (전체 맵 발표용 시안, 2026-12-23 사용자): 사장실 대포가 알바를 구역으로 쏘고, 알바는 일한 뒤 걸어서 돌아온다.
    /// 딴짓하는 알바를 누르면 대포에 들어가고, 구역 이름표를 누르면 그리로 발사된다. 딴짓은 벌이 아니다 — 그냥 두면 스스로 돌아온다.
    /// 여기 알바(`CannonCrew`)는 고용 명단에 없고 실제 상자 흐름에 영향을 주지 않는다. `FullMapFinalForm`이 `Begin`을 부른다.
    /// </summary>
    [DefaultExecutionOrder(-60)] // StaffDragger(-50) · 조이스틱보다 먼저 손가락을 잡는다
    public sealed class CannonShow : MonoBehaviour
    {
        public enum Mischief { None, Roof, Nap, Chair }

        [System.Serializable]
        public struct Zone
        {
            public string name;
            public Color color;
            public Vector3 at;
            [Tooltip("새로 세울 건물 (이미 있는 랜드마크면 비움)")] public GameObject building;
            public int crew;
            public Mischief mischief;
        }

        [SerializeField] Zone[] zones;
        [SerializeField, Tooltip("대포: 자식 `Barrel`(돌아가는 포신, +z가 앞) · 그 아래 `Muzzle`(포구)")] GameObject cannon;
        [SerializeField, Tooltip("사장실 가운데에서 대포까지")] Vector3 cannonOffset = new(-4.3f, 0f, 4.3f);

        const float ShotInterval = 0.6f;   // `임시`
        const float AimSeconds = 8f;       // 구역을 안 고르면 아무 데나 쏜다 `임시`
        const int MaxSlackers = 4;         // `임시`
        const int MaxLoaded = 5;
        const float ExciteSeconds = 8f;    // `임시`
        const int NoPointer = int.MinValue;

        public static CannonShow Instance { get; private set; }

        /// <summary>그 손가락으로 방금 딴짓하는 알바를 눌렀는가 (조이스틱 · 알바 끌기가 건너뛴다).</summary>
        public static bool Claims(int id) => Instance != null && Instance.claimed == id;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        readonly List<CannonCrew> crews = new();
        readonly Queue<CannonCrew> waiting = new();   // 대포 안에서 차례를 기다린다 (자동 발사)
        readonly List<CannonCrew> loaded = new();     // 딴짓하다 잡혀 조준을 기다린다
        readonly List<CannonCrew> slackers = new();
        readonly List<(CannonCrew who, RectTransform rect)> bubbles = new();
        readonly Stack<RectTransform> spareBubbles = new();
        readonly List<RectTransform> tags = new();
        float[] excitedUntil;
        Transform root, office, barrel, muzzle, chair;
        CannonCrew sitter;
        Canvas canvas;
        TMP_FontAsset font;
        float nextShot, aimUntil;
        int claimed = NoPointer;

        public bool Running => root != null;
        public int Slackers => slackers.Count;
        public int Loaded => loaded.Count;
        public Zone[] Zones => zones;
        public Vector3 Muzzle => muzzle.position;
        public Transform Chair => chair;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ── 켜고 끄기 ─────────────────────────────────────────

        /// <summary>대포 · 새 건물 · 색 길 · 알바를 만든다. 부른 뒤 `SiteGrid.NotifyMoved`로 길찾기를 다시 굽는다.</summary>
        public void Begin()
        {
            if (Running) return;
            foreach (var entry in SiteGrid.Instance.Entries)
                if (entry.instance != null && entry.instance.gameObject.activeSelf && entry.instance.Kind != SiteModule.ModuleKind.Empty) office = entry.instance.transform;
            foreach (var placed in office.GetComponentsInChildren<PlacedObject>())
                if (placed.Id == "BossComputer") chair = FindDeep(placed.transform, "Offiice_Chair"); // 모델 이름이 원래 이렇다

            root = new GameObject("CannonShow").transform;
            root.SetParent(SiteGrid.Instance.transform, false); // 길찾기는 Site 아래 충돌체만 장애물로 읽는다
            var tower = Instantiate(cannon, office.position + cannonOffset, Quaternion.identity, root).transform;
            barrel = FindDeep(tower, "Barrel");
            muzzle = FindDeep(tower, "Muzzle");
            BuildRoads();
            excitedUntil = new float[zones.Length];
            BuildCanvas();

            var most = 0;
            foreach (var zone in zones)
            {
                if (zone.building != null) Instantiate(zone.building, zone.at, Quaternion.identity, root);
                most = Mathf.Max(most, zone.crew);
            }
            for (var n = 0; n < most; n++) // 구역마다 돌아가며 줄을 세워 처음부터 사방으로 나간다
                for (var z = 0; z < zones.Length; z++)
                {
                    if (n >= zones[z].crew) continue;
                    var go = Instantiate(FullMap.Instance.Config.StationCrew, office.position, Quaternion.identity, root);
                    go.GetComponent<Rail.StationCrew>().enabled = false; // 모습만 같이 쓴다
                    var crew = go.AddComponent<CannonCrew>();
                    crew.Setup(this, z);
                    crews.Add(crew);
                }
            nextShot = Time.time + 1.5f; // 길찾기를 다시 구운 뒤
        }

        public void End()
        {
            if (!Running) return;
            root.gameObject.SetActive(false); // Destroy는 프레임 끝 — 길찾기가 바로 다시 굽게
            Destroy(root.gameObject);
            root = null;
            sitter = null;
            crews.Clear();
            waiting.Clear();
            loaded.Clear();
            slackers.Clear();
            bubbles.Clear();
            spareBubbles.Clear();
            tags.Clear();
            SiteGrid.Instance.NotifyMoved();
        }

        static Transform FindDeep(Transform from, string name)
        {
            foreach (var t in from.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>사장실에서 구역마다 뻗는 길과 둥근 바닥. 메시 하나.</summary>
        void BuildRoads()
        {
            var verts = new List<Vector3>();
            var colors = new List<Color>();
            var tris = new List<int>();
            foreach (var zone in zones)
            {
                var to = zone.at - office.position;
                to.y = 0f;
                to.Normalize();
                var side = Vector3.Cross(Vector3.up, to);
                var start = office.position + to * (6f / Mathf.Max(Mathf.Abs(to.x), Mathf.Abs(to.z))); // 사장실 벽 밖에서 시작
                Strip(start, zone.at, side * 2.1f, new Color(1f, 1f, 1f, 0.85f), 0.06f);
                Strip(start, zone.at, side * 1.6f, WithAlpha(zone.color, 0.9f), 0.065f);
                const int Sides = 40;
                Disc(zone.at, 9.4f, Sides, new Color(1f, 1f, 1f, 0.85f), 0.07f);
                Disc(zone.at, 8.9f, Sides, WithAlpha(zone.color, 0.9f), 0.075f);
            }
            var mesh = new Mesh { name = "CannonRoads" };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            var go = new GameObject("Roads", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GameManager.Instance.Database.Logistics.BeltOverlayMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sortingOrder = -2; // 적재함 바닥 표시(FloorMarks −1)보다 아래

            void Strip(Vector3 a, Vector3 b, Vector3 half, Color color, float y)
            {
                var i = verts.Count;
                foreach (var p in new[] { a - half, b - half, b + half, a + half })
                {
                    verts.Add(new Vector3(p.x, y, p.z));
                    colors.Add(color);
                }
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            void Disc(Vector3 c, float radius, int sides, Color color, float y)
            {
                var i = verts.Count;
                verts.Add(new Vector3(c.x, y, c.z));
                colors.Add(color);
                for (var k = 0; k <= sides; k++)
                {
                    var a = k * Mathf.PI * 2f / sides;
                    verts.Add(new Vector3(c.x + Mathf.Sin(a) * radius, y, c.z + Mathf.Cos(a) * radius));
                    colors.Add(color);
                    if (k > 0) tris.AddRange(new[] { i, i + k, i + k + 1 });
                }
            }
        }

        static Color WithAlpha(Color c, float a) => new(c.r, c.g, c.b, a);

        // ── 매 프레임 ─────────────────────────────────────────

        void Update()
        {
            if (!Running) return;
            if (claimed != NoPointer && !PointerInput.TryGet(claimed, out _)) claimed = NoPointer;
            var blocked = GameManager.Instance.IsGameplayInputBlocked || Camera.main == null;
            canvas.enabled = !blocked;
            if (blocked) return;
            TryCatch();
            Shoot();
        }

        void LateUpdate()
        {
            if (Running && canvas.enabled) PlaceLabels();
        }

        void Shoot()
        {
            if (loaded.Count > 0)
            {
                if (Time.time >= aimUntil) FireAt(Random.Range(0, zones.Length));
                return;
            }
            if (waiting.Count == 0 || Time.time < nextShot) return;
            nextShot = Time.time + ShotInterval;
            var crew = waiting.Dequeue();
            Aim(zones[crew.Zone].at);
            crew.Launch(crew.Zone, 0f, false);
        }

        /// <summary>잡아 둔 알바를 모두 그 구역으로 쏜다.</summary>
        public void FireAt(int zone)
        {
            if (loaded.Count == 0) return;
            Aim(zones[zone].at);
            for (var i = 0; i < loaded.Count; i++) loaded[i].Launch(zone, i * 0.12f, true);
            loaded.Clear();
            nextShot = Time.time + 1.5f;
            foreach (var tag in tags) tag.gameObject.SetActive(false);
            Smoke(Muzzle, 2.5f);
        }

        void Aim(Vector3 at)
        {
            var d = at - barrel.position;
            d.y = 0f;
            barrel.rotation = Quaternion.LookRotation(d) * Quaternion.Euler(-45f, 0f, 0f);
            barrel.DOKill(true);
            barrel.DOPunchScale(new Vector3(0.25f, 0.25f, -0.3f), 0.35f, 6, 0.5f).SetLink(barrel.gameObject);
        }

        public static void Smoke(Vector3 at, float scale) =>
            Vfx.VfxPool.Play(GameManager.Instance.Database.Logistics.OverflowSmoke, at, scale, 12, 0.15f, showZoomedOut: true);

        // ── 알바가 부르는 것 ───────────────────────────────────

        internal void Enter(CannonCrew crew) => waiting.Enqueue(crew);

        internal void Load(CannonCrew crew)
        {
            loaded.Add(crew);
            aimUntil = Time.time + AimSeconds;
            foreach (var tag in tags) tag.gameObject.SetActive(true);
        }

        internal bool Excited(int zone) => Time.time < excitedUntil[zone];

        internal void Excite(int zone) => excitedUntil[zone] = Time.time + ExciteSeconds;

        /// <summary>지금 딴짓을 시작해도 되는가. 사장 의자는 한 명만.</summary>
        internal bool MaySlackOff(CannonCrew crew, Mischief kind)
        {
            if (kind == Mischief.None) return false;
            var busy = 0;
            foreach (var other in crews) if (other.Plan != Mischief.None) busy++;
            if (busy >= MaxSlackers || kind == Mischief.Chair && (chair == null || sitter != null)) return false;
            if (kind == Mischief.Chair) sitter = crew;
            return true;
        }

        /// <summary>이미 누가 올라탔거나 가고 있는 기관차 · 적재함인가 (자리당 1명).</summary>
        internal bool Taken(Transform seat)
        {
            foreach (var other in crews) if (other.Seat == seat) return true;
            return false;
        }

        internal void SlackStarted(CannonCrew crew)
        {
            slackers.Add(crew);
            var rect = spareBubbles.Count > 0 ? spareBubbles.Pop() : NewLabel("Bubble", Color.white, new Color(0.24f, 0.16f, 0.1f), false);
            rect.GetComponentInChildren<TextMeshProUGUI>().text = crew.Plan switch { Mischief.Nap => "쿨쿨...", Mischief.Roof => "야호~!", _ => "내가 사장!" };
            rect.gameObject.SetActive(true);
            bubbles.Add((crew, rect));
        }

        internal void SlackEnded(CannonCrew crew)
        {
            if (sitter == crew) sitter = null;
            slackers.Remove(crew);
            for (var i = bubbles.Count - 1; i >= 0; i--)
            {
                if (bubbles[i].who != crew) continue;
                bubbles[i].rect.gameObject.SetActive(false);
                spareBubbles.Push(bubbles[i].rect);
                bubbles.RemoveAt(i);
            }
        }

        // ── 누르기 ────────────────────────────────────────────

        void TryCatch()
        {
            if (slackers.Count == 0 || loaded.Count >= MaxLoaded) return;
            var reach = Mathf.Min(Screen.width, Screen.height) * 0.09f;
            foreach (var pointer in PointerInput.Active)
            {
                if (pointer.Phase != TouchPhase.Began || UiHitTest.IsOverUi(pointer.Position)) continue;
                CannonCrew best = null;
                var bestDistance = reach;
                foreach (var crew in slackers)
                {
                    var body = (Vector2)Camera.main.WorldToScreenPoint(crew.transform.position + Vector3.up);
                    var bubble = body + Vector2.up * BubbleLift;
                    var distance = Mathf.Min(Vector2.Distance(body, pointer.Position), Vector2.Distance(bubble, pointer.Position)); // 말풍선을 눌러도 된다
                    if (distance >= bestDistance) continue;
                    best = crew;
                    bestDistance = distance;
                }
                if (best == null) continue;
                claimed = pointer.Id;
                best.Catch();
                return;
            }
        }

        // ── 화면 글자 ─────────────────────────────────────────

        static float Unit => Mathf.Min(Screen.width, Screen.height) / 900f; // 세로 · 가로 화면 모두 짧은 쪽 기준
        static float BubbleLift => 58f * Unit;

        void BuildCanvas()
        {
            font = System.Array.Find(Resources.FindObjectsOfTypeAll<TMP_FontAsset>(), f => f.name == "TmoneyRoundWindExtraBold SDF"); // 씬 UI가 이미 불러 둔 한글 폰트
            var go = new GameObject("Labels", typeof(Canvas), typeof(GraphicRaycaster));
            go.transform.SetParent(root, false);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400;
            for (var i = 0; i < zones.Length; i++)
            {
                var zone = i;
                var tag = NewLabel(zones[i].name, zones[i].color, Color.white, true);
                tag.GetComponent<Button>().onClick.AddListener(() => FireAt(zone));
                tag.gameObject.SetActive(false);
                tags.Add(tag);
            }
        }

        RectTransform NewLabel(string text, Color fill, Color ink, bool button)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(UIShape));
            var rect = (RectTransform)go.transform;
            rect.SetParent(canvas.transform, false);
            rect.sizeDelta = button ? new Vector2(190f, 72f) : new Vector2(136f, 50f);
            var shape = go.GetComponent<UIShape>();
            shape.Setup(UIShape.Kind.RoundRect, fill, new Color(0.24f, 0.16f, 0.1f), 5f, 20f);
            if (button)
            {
                shape.raycastTarget = true;
                go.AddComponent<Button>().targetGraphic = shape;
            }
            var label = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(rect, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.sizeDelta = Vector2.zero;
            if (font != null) label.font = font;
            label.text = text;
            label.color = ink;
            label.fontSize = button ? 36f : 26f;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            return rect;
        }

        void PlaceLabels()
        {
            var camera = Camera.main;
            var unit = Unit;
            foreach (var (who, rect) in bubbles)
            {
                rect.localScale = Vector3.one * unit;
                rect.position = (Vector2)camera.WorldToScreenPoint(who.transform.position + Vector3.up) + new Vector2(0f, BubbleLift + Mathf.Sin(Time.unscaledTime * 5f) * 5f * unit);
            }
            if (loaded.Count == 0) return;
            var margin = new Vector2(120f, 60f) * unit;
            for (var i = 0; i < tags.Count; i++) // 화면 밖 구역은 가장자리에 붙는다 — 어느 쪽인지 보이게
            {
                var p = (Vector2)camera.WorldToScreenPoint(zones[i].at + Vector3.up * 7f);
                p.x = Mathf.Clamp(p.x, margin.x, Screen.width - margin.x);
                p.y = Mathf.Clamp(p.y, margin.y, Screen.height - margin.y);
                tags[i].position = p;
                tags[i].localScale = Vector3.one * (unit * (1f + Mathf.Sin(Time.unscaledTime * 6f + i) * 0.05f));
            }
        }
    }
}
