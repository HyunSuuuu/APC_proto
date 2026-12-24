using APC.Logistics;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 선반 머리 간판 (2026-12-24 사용자 `확정`, 전체 맵): 선반 뒤쪽 끝 기둥 위에 선 장난감 블록 판. 앞뒤 양면에 이름 · n/m · 게이지를 적어 시점을 돌려도 읽힌다.
    /// 줌아웃하면 글자를 지우고, 90% 넘은 선반만 판 전체가 분홍 + 빼기 표시. 선반을 누르면 <see cref="ShelfPanel"/>.
    /// </summary>
    public sealed class ShelfSign : MonoBehaviour
    {
        // 샘플 단위(px) — docs/samples/shelf_sign_sample.html. 판 폭 296 = 선반 폭
        const float Width = 296f, Height = 102f;
        const float Depth = 0.26f, StudHeight = 0.13f; // m

        internal static readonly Color Ink = new Color32(0x73, 0x54, 0x3D, 255), Cream = new Color32(0xFF, 0xFA, 0xE8, 255), Sunny = new Color32(0xFF, 0xD9, 0x61, 255);
        static readonly Color Pinky = new Color32(0xFA, 0x9E, 0xA8, 255), Mint = new Color32(0x9E, 0xE3, 0xBD, 255), Track = new Color32(0xDC, 0xCF, 0xBA, 255);

        static Mesh boardMesh;
        static Material faceMaterial;

        Shelf shelf;
        Renderer icon;
        MeshRenderer board;
        Renderer[] all;
        readonly TextMeshPro[] counts = new TextMeshPro[2], names = new TextMeshPro[2];
        Mesh face;
        Material wood, alarmWood;
        Bounds body; // 선반 로컬, 간판 뺀 몸통
        float unit; // 1px = 몇 m
        bool hidden, popping = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => (boardMesh, faceMaterial) = (null, null);

        // ── 상태 색 (패널과 같이 씀) ──

        /// <summary>적재율 (%). 100은 정말 가득일 때만.</summary>
        public static int Percent(int stored, int capacity) =>
            capacity <= 0 ? 0 : stored >= capacity ? 100 : Mathf.Min(99, Mathf.RoundToInt(100f * stored / capacity));

        /// <summary>0 여유 · 1 60%부터 · 2 거의 참 (`overflowWarnRatio`).</summary>
        public static int Level(int percent) =>
            percent >= Mathf.RoundToInt(Core.GameManager.Instance.Database.Logistics.OverflowWarnRatio * 100f) ? 2 : percent >= 60 ? 1 : 0; // 60 `임시`

        public static Color Fill(int level) => level == 2 ? Pinky : level == 1 ? Sunny : Mint;

        /// <summary>품목 색(상자 색) 위의 이름 글자 — 밝은 색(노랑)만 갈색, 나머지는 크림.</summary>
        public static Color NameColor(Color item) => item.grayscale > 0.65f ? Ink : Cream;

        // ── 만들기 ──

        /// <summary>선반 뒤쪽 끝에 세우고 옛 글자 · 품목 색 판은 끈다. 등장 연출(크기 0 → 1) 중에 불러도 크기 1 기준으로 만든다.</summary>
        public static ShelfSign Create(Shelf shelf, Transform parent, Renderer icon)
        {
            shelf.CountLabel.enabled = false;
            if (icon != null) icon.enabled = false; // 간판 이름 색이 대신한다
            var sign = new GameObject("Sign").AddComponent<ShelfSign>();
            sign.shelf = shelf;
            sign.icon = icon;
            sign.transform.SetParent(parent, false);
            var root = shelf.transform;
            var scale = root.localScale;
            root.localScale = Vector3.one;
            sign.Build();
            root.localScale = scale;
            ShelfPanel.Wake();
            return sign;
        }

        Bounds BodyBounds()
        {
            var root = shelf.transform;
            var bounds = new Bounds();
            var first = true;
            foreach (var r in shelf.ModelRenderers)
            {
                if (r == icon || !r.gameObject.activeInHierarchy) continue;
                var toRoot = root.worldToLocalMatrix * r.localToWorldMatrix;
                var box = r.localBounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = box.center + Vector3.Scale(box.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1));
                    var p = toRoot.MultiplyPoint3x4(corner);
                    if (first) bounds = new Bounds(p, Vector3.zero);
                    else bounds.Encapsulate(p);
                    first = false;
                }
            }
            return bounds;
        }

        /// <summary>지금 단계 모델의 꼭대기에 맞춰 세운다 — 단계가 오르면 선반이 높아진다.</summary>
        public void Fit()
        {
            body = BodyBounds();
            if (unit == 0f) unit = body.size.x / Width;
            transform.position = shelf.transform.TransformPoint(new Vector3(body.center.x, body.max.y + Height * unit * 0.5f, body.max.z - Depth * 0.5f));
            transform.rotation = shelf.transform.rotation;
        }

        void Build()
        {
            Fit();
            if (boardMesh == null) boardMesh = BuildBoard(unit); // shortcut: 선반 폭이 모두 같다고 보고 하나를 같이 쓴다, 폭이 다른 선반이 생기면 폭마다 만든다
            board = gameObject.AddComponent<MeshRenderer>();
            gameObject.AddComponent<MeshFilter>().sharedMesh = boardMesh;
            if (icon != null)
            {
                board.sharedMaterials = new[] { icon.sharedMaterial };
                Visuals.TintedMaterials.Apply(board, Pinky);
                alarmWood = board.sharedMaterial;
                Visuals.TintedMaterials.Apply(board, Sunny);
                wood = board.sharedMaterial;
            }

            if (faceMaterial == null) faceMaterial = new Material(Shader.Find("Sprites/Default")) { name = "ShelfSignFace" };
            face = new Mesh { name = "ShelfSignFace" };
            for (var side = 0; side < 2; side++)
            {
                var plate = new GameObject(side == 0 ? "Front" : "Back").transform;
                plate.SetParent(transform, false);
                plate.localPosition = new Vector3(0f, 0f, (side == 0 ? -1f : 1f) * (Depth * 0.5f + 0.008f));
                plate.localRotation = Quaternion.Euler(0f, side * 180f, 0f);
                plate.gameObject.AddComponent<MeshFilter>().sharedMesh = face;
                var renderer = plate.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = faceMaterial;
                renderer.sortingOrder = 1;
                names[side] = Text(plate, "Name", Box(17f, 17f, 82f, 68f), 50f);
                names[side].text = shelf.Code;
                names[side].color = NameColor(shelf.Item.TapeColor);
                counts[side] = Text(plate, "Count", Box(110f, 12f, 170f, 56f), 54f);
            }
            all = GetComponentsInChildren<Renderer>();
            Refresh();
            var rig = Cameras.CameraRig.Instance;
            if (rig != null) rig.ZoomedOut.Subscribe(_ => Refresh()).AddTo(this);
        }

        TextMeshPro Text(Transform parent, string label, Rect box, float size)
        {
            var text = new GameObject(label).AddComponent<TextMeshPro>();
            text.transform.SetParent(parent, false);
            text.transform.localPosition = new Vector3(box.center.x, box.center.y, -0.008f);
            text.rectTransform.sizeDelta = box.size;
            text.font = shelf.CountLabel.font;
            text.color = Ink;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = true; // 숫자가 길어지면 줄인다 (135/90)
            text.fontSizeMin = 1f;
            text.fontSizeMax = size * unit * 10f;
            text.sortingOrder = 2;
            return text;
        }

        /// <summary>샘플 좌표(왼쪽 위 원점, px) → 판 가운데 원점 m.</summary>
        Rect Box(float x, float y, float width, float height) =>
            new((x - Width * 0.5f) * unit, (Height * 0.5f - y - height) * unit, width * unit, height * unit);

        static Mesh BuildBoard(float unit)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var parts = new CombineInstance[5];
            parts[0] = Part(Vector3.zero, new Vector3(Width * unit, Height * unit, Depth));
            for (var i = 0; i < 4; i++) // 블록 꼭지
                parts[i + 1] = Part(new Vector3((i - 1.5f) * 65f * unit, Height * unit * 0.5f + StudHeight * 0.5f, 0f), new Vector3(42f * unit, StudHeight, Depth * 0.62f));
            var mesh = new Mesh { name = "ShelfSignBoard" };
            mesh.CombineMeshes(parts);
            return mesh;

            CombineInstance Part(Vector3 at, Vector3 size) => new() { mesh = cube, transform = Matrix4x4.TRS(at, Quaternion.identity, size) };
        }

        void OnDestroy() => Destroy(face);

        // ── 내용 ──

        /// <summary>수량 · 용량 · 줌이 바뀔 때.</summary>
        public void Refresh()
        {
            var far = Cameras.CameraRig.Instance != null && Cameras.CameraRig.Instance.ZoomedOut.CurrentValue;
            var percent = Percent(shelf.Stored, shelf.Capacity);
            var level = Level(percent);
            var alarm = far && level == 2;
            if (wood != null) board.sharedMaterial = alarm ? alarmWood : wood;
            for (var side = 0; side < 2; side++)
            {
                names[side].enabled = counts[side].enabled = !far;
                if (!far) counts[side].text = $"{shelf.Stored}/{shelf.Capacity}";
            }

            using var vh = new VertexHelper();
            Draw(vh, Box(7f, 7f, Width - 14f, Height - 14f), 16f, alarm ? Fill(2) : Cream);
            if (alarm) Draw(vh, Box(Width * 0.5f - 47f, Height * 0.5f - 11f, 94f, 22f), 11f, new Color32(0xDB, 0x5C, 0x61, 255)); // 빼기 표시
            else if (!far)
            {
                Draw(vh, Box(17f, 17f, 82f, 68f), 14f, shelf.Item.TapeColor);
                Draw(vh, Box(112f, 68f, 166f, 17f), 8.5f, Track);
                if (percent > 0) Draw(vh, Box(112f, 68f, Mathf.Max(17f, 166f * percent / 100f), 17f), 8.5f, Fill(level));
            }
            vh.FillMesh(face);
            face.RecalculateBounds();
        }

        void Draw(VertexHelper vh, Rect rect, float radius, Color color) =>
            UIMesh.RoundRect(vh, rect, radius * unit, QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color); // 메시 정점 색은 UI와 달리 저절로 안 바뀐다

        /// <summary>간판이 플레이어를 가리는 동안 숨긴다 (선반 몸통은 구멍 — Shelf.LateUpdate).</summary>
        void LateUpdate()
        {
            var small = !Mathf.Approximately(shelf.transform.localScale.y, 1f);
            if (popping && !small) // TMP는 크기 0을 거치면 글자가 사라진 채로 남는다 → 연출이 끝나면 다시
            {
                Fit();
                for (var i = 0; i < 2; i++)
                {
                    names[i].ForceMeshUpdate();
                    counts[i].ForceMeshUpdate();
                }
            }
            popping = small;
            var covers = CoversPlayer();
            if (covers == hidden) return;
            hidden = covers;
            foreach (var r in all) r.forceRenderingOff = covers;
        }

        // WallCutout.Covers는 구멍 반지름만큼 넉넉해서 옆에만 서도 간판이 사라진다 → 몸에서 카메라로 쏜 선이 판에 닿을 때만
        bool CoversPlayer()
        {
            var player = Visuals.WallCutout.Active;
            var cam = Camera.main;
            if (player == null || cam == null) return false;
            var box = board.bounds;
            box.Expand(0.5f);
            for (var i = 0; i < 3; i++)
                if (box.IntersectRay(new Ray(player.transform.position + Vector3.up * (0.2f + i * 0.8f), -cam.transform.forward))) return true;
            return false;
        }

        // ── 누르기 ──

        /// <summary>화면에서 쏜 선이 선반 몸통이나 간판에 닿은 거리. 안 닿으면 false.</summary>
        public bool Hit(Ray ray, out float distance)
        {
            var root = shelf.transform;
            var local = new Ray(root.InverseTransformPoint(ray.origin), root.InverseTransformDirection(ray.direction));
            var top = new Bounds(new Vector3(body.center.x, body.max.y + Height * unit * 0.5f, body.max.z - Depth * 0.5f), new Vector3(Width * unit, Height * unit, Depth));
            var hitBody = body.IntersectRay(local, out var a);
            var hitTop = top.IntersectRay(local, out var b);
            distance = Mathf.Min(hitBody ? a : float.MaxValue, hitTop ? b : float.MaxValue);
            return hitBody || hitTop;
        }

        /// <summary>눌렸을 때 까딱.</summary>
        public void Nod()
        {
            transform.DOKill(true);
            transform.DOPunchScale(new Vector3(0.05f, 0.14f, 0.05f), 0.35f, 5, 0.6f).SetUpdate(true).SetLink(gameObject);
        }
    }
}
