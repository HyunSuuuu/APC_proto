using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 성 맵의 모습만 있는 것 (2026-12-23, 최종 형태 그림): 구역 테두리 띠 · 하차 · 상차 쪽 미끄럼틀 `임시` · 양쪽 끝 기차 가지. 충돌체 · 상자 흐름 없음.
    /// </summary>
    public static class CastleDecor
    {
        static readonly Color32 PurpleTrain = new(150, 104, 232, 255);
        static GameObject frames;
        static Mesh frameMesh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => (frames, frameMesh) = (null, null);

        // ── 구역 테두리: 건물 · 보관 묶음마다 바닥에 색 띠 하나 (메시 하나 · 재질 하나) ──

        /// <summary>구역 (가운데 x · z, 크기, 성 팔레트 색 번호).</summary>
        static IEnumerable<(Rect rect, int color)> Zones(int stage)
        {
            Rect? shelves = null;
            foreach (var spot in CastleStages.Spots(stage))
            {
                if (spot.Id.StartsWith("Shelf")) // 붙어 있는 적재함은 한 구역
                {
                    var one = new Rect(spot.X - 4f, spot.Z - 2f, 8f, 4f);
                    if (shelves is { } s && Mathf.Abs(s.center.x - spot.X) <= s.width && spot.Z > s.yMin - 6f) shelves = Rect.MinMaxRect(Mathf.Min(s.xMin, one.xMin), Mathf.Min(s.yMin, one.yMin), Mathf.Max(s.xMax, one.xMax), Mathf.Max(s.yMax, one.yMax));
                    else
                    {
                        if (shelves is { } done) yield return (done, 8);
                        shelves = one;
                    }
                    continue;
                }
                var color = spot.Id switch
                {
                    CastleStages.Sorter => 6, CastleStages.Cold => 4, CastleStages.Warm => 11, CastleStages.Rest => 13, CastleStages.Training => 7, CastleStages.Workshop => 3, _ => -1,
                };
                if (color >= 0) yield return (new Rect(spot.X - 6f, spot.Z - 6f, 12f, 12f), color);
            }
            if (shelves is { } last) yield return (last, 8);
        }

        public static void Frames(int stage)
        {
            if (frames != null) Object.Destroy(frames);
            if (frameMesh != null) Object.Destroy(frameMesh);
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            void Strip(float x0, float z0, float x1, float z1, int color)
            {
                var i = v.Count;
                v.Add(new Vector3(x0, 0f, z0)); v.Add(new Vector3(x0, 0f, z1)); v.Add(new Vector3(x1, 0f, z1)); v.Add(new Vector3(x1, 0f, z0));
                for (var k = 0; k < 4; k++) uv.Add(new Vector2((color % 4 + 0.5f) / 4f, (color / 4 + 0.5f) / 4f));
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            foreach (var (r, color) in Zones(stage))
            {
                const float w = 0.25f, corner = 2f; // 변은 가는 띠, 모서리는 굵게
                Strip(r.xMin, r.yMin, r.xMax, r.yMin + w, color);
                Strip(r.xMin, r.yMax - w, r.xMax, r.yMax, color);
                Strip(r.xMin, r.yMin, r.xMin + w, r.yMax, color);
                Strip(r.xMax - w, r.yMin, r.xMax, r.yMax, color);
                foreach (var x in new[] { r.xMin, r.xMax - corner })
                {
                    Strip(x, r.yMin, x + corner, r.yMin + w * 2f, color);
                    Strip(x, r.yMax - w * 2f, x + corner, r.yMax, color);
                }
                foreach (var z in new[] { r.yMin, r.yMax - corner })
                {
                    Strip(r.xMin, z, r.xMin + w * 2f, z + corner, color);
                    Strip(r.xMax - w * 2f, z, r.xMax, z + corner, color);
                }
            }
            frameMesh = new Mesh { name = "ZoneFrames" };
            frameMesh.SetVertices(v);
            frameMesh.SetUVs(0, uv);
            var up = new Vector3[v.Count];
            System.Array.Fill(up, Vector3.up);
            frameMesh.SetNormals(up);
            frameMesh.SetTriangles(t, 0);
            frames = new GameObject("ZoneFrames", typeof(MeshFilter), typeof(MeshRenderer));
            frames.transform.SetParent(SiteGrid.Instance.transform, false);
            frames.transform.position = new Vector3(0f, 0.015f, 0f);
            frames.GetComponent<MeshFilter>().sharedMesh = frameMesh;
            frames.GetComponent<MeshRenderer>().sharedMaterial = FullMap.Instance.Config.PaletteMaterial;
        }

        // ── 기차 가지 · 미끄럼틀 (기차를 열 때 한 번) ─────────────

        static readonly List<Mesh> made = new();

        public static void Logistics()
        {
            var root = new GameObject("CastleDecor").transform;
            root.SetParent(SiteGrid.Instance.transform, false);
            var config = FullMap.Instance.Config;
            var rails = new GameObject("SpurRails").transform;
            rails.SetParent(root, false);
            foreach (var (from, to, z) in CastleStages.Spurs)
            {
                for (var x = from; x < to; x++) Object.Instantiate(config.RailStraight, new Vector3(x, 0f, z), Quaternion.Euler(0f, 90f, 0f), rails);
                Shuttle(root, from, to, z);
            }
            ModuleFloor.Combine(rails, "SpurRail", null, made);

            var slides = new GameObject("Slides").transform;
            slides.SetParent(root, false);
            var cells = CastleStages.Cells(CastleStages.Count);
            Slide(slides, 14f, 8f, CastleStages.Spurs[0].from, CastleStages.Spurs[0].z, -(cells.yMax - 2) * 12f);
            Slide(slides, 119f, 124.5f, CastleStages.Spurs[1].to, CastleStages.Spurs[1].z, -(cells.yMax - 3) * 12f); // 맨 아래 줄은 사장실
            ModuleFloor.Combine(slides, "Slide", null, made);
        }

        /// <summary>벽을 따라 길게 뻗은 관 하나 + 칸마다 문 쪽 가지 + 기차로 내려가는 관.</summary>
        static void Slide(Transform root, float trunk, float door, float train, float trainZ, float bottom)
        {
            const float y = 3.6f;
            Pipe(root, new Vector3(trunk, y, 2f), new Vector3(trunk, y, bottom - 2f), 0.42f);
            for (var z = 0f; z >= bottom; z -= 12f)
            {
                Pipe(root, new Vector3(trunk, y, z), new Vector3(door, y + 0.9f, z), 0.34f);
                Pipe(root, new Vector3(trunk, 0f, z + 6f), new Vector3(trunk, y, z + 6f), 0.14f);
            }
            Pipe(root, new Vector3(trunk, y, trainZ), new Vector3(train, 1.3f, trainZ), 0.42f);
        }

        static void Pipe(Transform root, Vector3 a, Vector3 b, float radius)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>()); // 길찾기가 장애물로 읽지 않게
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a));
            go.transform.localScale = new Vector3(radius * 2f, (b - a).magnitude * 0.5f, radius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = FullMap.Instance.Config.SlideMaterial;
        }

        /// <summary>미끄럼틀과 고리 사이를 오가는 보라 기차.</summary>
        static void Shuttle(Transform root, float from, float to, float z)
        {
            var config = FullMap.Instance.Config;
            var train = new GameObject("SpurTrain").transform;
            train.SetParent(root, false);
            var recolored = new Dictionary<Material, Material>();
            const int cars = 2;
            const float step = 2.4f;
            for (var i = 0; i <= cars; i++)
            {
                var piece = Object.Instantiate(i == 0 ? config.TrainEngine : config.TrainCar, train);
                piece.transform.localPosition = new Vector3(0f, 0f, -i * step);
                Rail.TrainService.AttachShadow(piece);
                foreach (var renderer in piece.GetComponentsInChildren<Renderer>())
                {
                    if (!renderer.sharedMaterial.name.StartsWith("M_Train_Red")) continue;
                    if (!recolored.TryGetValue(renderer.sharedMaterial, out var purple)) recolored[renderer.sharedMaterial] = purple = new Material(renderer.sharedMaterial) { color = PurpleTrain };
                    renderer.sharedMaterial = purple;
                }
            }
            train.rotation = Quaternion.Euler(0f, 90f, 0f);
            float start = from + cars * step + 1.2f, end = to - 1.2f;
            train.position = new Vector3(start, 0f, z);
            DOTween.Sequence().SetLink(train.gameObject).SetLoops(-1)
                .AppendInterval(1.5f).Append(train.DOMoveX(end, (end - start) / 4f).SetEase(Ease.InOutSine))
                .AppendInterval(1.5f).Append(train.DOMoveX(start, (end - start) / 4f).SetEase(Ease.InOutSine));
        }
    }
}
