using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 교육 시설 칠판 (2026-12-24 사용자): 분필이 받침에서 튀어 올라 글씨를 막 쓰고 돌아가면, 지우개가 나와 지우고 돌아간다 — 되풀이.
    /// 글씨는 바퀴마다 새로 만든 획을 메시 하나로 그리고, 쓴 만큼 · 안 지운 만큼만 삼각형을 켠다. DOTween 무료 기능만 쓴다.
    /// 좌표는 모두 이 오브젝트(건물 `Art`) 로컬. 받침 위 분필 · 지우개 자리는 프리팹에 놓인 그대로.
    /// </summary>
    public sealed class ChalkboardShow : MonoBehaviour
    {
        [SerializeField, Tooltip("분필 뿌리 = 촉 끝, 위쪽(y)이 몸통")] Transform chalk;
        [SerializeField, Tooltip("지우개 뿌리 = 닦는 면, 앞(z)이 칠판 쪽")] Transform eraser;
        [SerializeField, Tooltip("글씨 메시")] MeshFilter writing;

        const float BoardZ = 1.355f, Left = -2.45f, Right = 2.45f, TopRow = 4.3f, RowGap = 0.9f; // 칠판(5.8 × 3) 안쪽
        const int Rows = 3;
        const float ChalkWidth = 0.1f;
        const float WriteSeconds = 5f, WipeSeconds = 3.2f, HopSeconds = 0.5f, ReadSeconds = 1.2f, RestSeconds = 0.6f; // `임시`
        static readonly Vector2 WipeHalf = new(0.65f, 0.4f); // 지우개가 닦는 넓이의 반 (지우개 기준 긴 쪽 · 짧은 쪽)
        static readonly Quaternion EraserHold = Quaternion.Euler(0f, 0f, -45f); // 긴 쪽이 미는 방향(↙ ↗)과 직각
        static readonly Vector3[] WipePath = DiagonalPath();

        readonly List<Vector2> points = new();
        readonly List<bool> inked = new();   // points[i] → [i + 1]을 긋나 (아니면 분필을 떼고 옮김)
        readonly List<bool> wiped = new();
        readonly List<float> along = new();  // 처음부터 잰 길이
        readonly List<Vector3> vertices = new(), normals = new();
        readonly List<int> triangles = new();
        Mesh mesh;
        Vector3 chalkRest, eraserRest;
        Quaternion chalkRestTurn, eraserRestTurn;
        static readonly Quaternion ChalkHold = Quaternion.FromToRotation(Vector3.up, new Vector3(0.45f, 0.4f, -0.8f));

        void Start()
        {
            mesh = new Mesh { name = "ChalkWriting" };
            mesh.MarkDynamic();
            writing.sharedMesh = mesh;
            (chalkRest, chalkRestTurn) = (chalk.localPosition, chalk.localRotation);
            (eraserRest, eraserRestTurn) = (eraser.localPosition, eraser.localRotation);
            Play();
        }

        void OnDestroy() => Destroy(mesh);

        void Play()
        {
            Scribble();
            DOTween.Sequence().SetLink(gameObject, LinkBehaviour.PauseOnDisablePlayOnEnable)
                .Append(Hop(chalk, OnBoard(points[0]), ChalkHold))
                .Append(DOVirtual.Float(0f, along[^1], WriteSeconds, Write).SetEase(Ease.Linear))
                .Append(Hop(chalk, chalkRest, chalkRestTurn))
                .AppendInterval(ReadSeconds)
                .Append(Hop(eraser, WipePath[0], EraserHold))
                .Append(eraser.DOLocalPath(WipePath, WipeSeconds).SetEase(Ease.InOutSine).OnUpdate(Rub))
                .AppendCallback(mesh.Clear) // 구석에 남은 획까지
                .Append(Hop(eraser, eraserRest, eraserRestTurn))
                .AppendInterval(RestSeconds)
                .OnComplete(Play);
        }

        static Tween Hop(Transform what, Vector3 to, Quaternion turn) => DOTween.Sequence()
            .Append(what.DOLocalMove(to, HopSeconds).SetEase(Ease.InOutSine))
            .Join(what.DOLocalRotateQuaternion(turn, HopSeconds).SetEase(Ease.InOutSine))
            .Join(what.DOPunchScale(Vector3.one * 0.25f, HopSeconds, 3, 0.5f));

        static Vector3 OnBoard(Vector2 p, float lift = 0f) => new(p.x, p.y, BoardZ - lift);

        // ── 쓰기 ──

        /// <summary>필기체처럼 동글동글 이어진 낱말을 줄마다 몇 개씩.</summary>
        void Scribble()
        {
            points.Clear();
            inked.Clear();
            for (var row = 0; row < Rows; row++)
            {
                var y = TopRow - row * RowGap;
                var x = Left + Random.Range(0f, 0.3f);
                var end = row == Rows - 1 ? Random.Range(0f, Right) : Right; // 마지막 줄은 짧게 끝나기도
                while (x < end - 0.5f)
                {
                    var loops = Mathf.Min(Random.Range(2, 6), Mathf.FloorToInt((end - x) / 0.3f));
                    if (loops < 1) break;
                    if (inked.Count > 0) inked[^1] = false; // 앞 낱말에서 떼고 옮김
                    for (var loop = 0; loop < loops; loop++)
                    {
                        var tall = Random.Range(0.12f, 0.33f);
                        for (var i = 0; i < 12; i++)
                        {
                            var angle = i / 12f * Mathf.PI * 2f;
                            points.Add(new Vector2(x + (loop + i / 12f) * 0.3f + Mathf.Sin(angle) * 0.13f, y - 0.2f + (1f - Mathf.Cos(angle)) * tall));
                            inked.Add(true);
                        }
                    }
                    x += loops * 0.3f + 0.35f;
                }
            }
            inked[^1] = false;

            along.Clear();
            wiped.Clear();
            vertices.Clear();
            normals.Clear();
            for (var i = 0; i < points.Count; i++)
            {
                along.Add(i == 0 ? 0f : along[i - 1] + Vector2.Distance(points[i - 1], points[i]));
                wiped.Add(false);
                var before = i > 0 && inked[i - 1] ? points[i - 1] : points[i];
                var after = inked[i] ? points[i + 1] : points[i];
                var side = Vector2.Perpendicular(after - before).normalized * (ChalkWidth * 0.5f);
                vertices.Add(OnBoard(points[i] + side));
                vertices.Add(OnBoard(points[i] - side));
                normals.Add(Vector3.back);
                normals.Add(Vector3.back);
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.bounds = new Bounds(new Vector3(0f, TopRow - RowGap, BoardZ), new Vector3(6f, 3.2f, 0.2f));
        }

        void Write(float length)
        {
            var i = along.BinarySearch(length);
            if (i < 0) i = ~i - 1;
            i = Mathf.Clamp(i, 0, points.Count - 2);
            var part = Mathf.InverseLerp(along[i], along[i + 1], length);
            chalk.localPosition = OnBoard(Vector2.Lerp(points[i], points[i + 1], part), inked[i] ? 0f : Mathf.Sin(part * Mathf.PI) * 0.25f);
            Show(i + (part >= 1f ? 1 : 0));
        }

        /// <summary>앞에서부터 count개 획 중 안 지운 것만 켠다.</summary>
        void Show(int count)
        {
            triangles.Clear();
            for (var i = 0; i < count && i < points.Count - 1; i++)
            {
                if (!inked[i] || wiped[i]) continue;
                var v = i * 2;
                triangles.Add(v);
                triangles.Add(v + 2);
                triangles.Add(v + 3);
                triangles.Add(v);
                triangles.Add(v + 3);
                triangles.Add(v + 1);
            }
            mesh.SetTriangles(triangles, 0, false);
        }

        // ── 지우기 ──

        /// <summary>왼쪽 위 구석에서 오른쪽 아래 구석까지, 45° 대각선(↙ ↗)으로 왔다 갔다 (2026-12-24 사용자).</summary>
        static Vector3[] DiagonalPath()
        {
            const float left = -2.3f, right = 2.3f, top = 4.4f, height = 1.95f; // 기울인 지우개가 테두리를 넘지 않는 범위
            const int gaps = 7; // 이 수여야 대각선이 네 구석을 모두 지난다
            var path = new Vector3[(gaps + 1) * 2];
            for (var i = 0; i <= gaps; i++)
            {
                var x = Mathf.Lerp(left, right + height, i / (float)gaps); // 대각선이 윗변과 만나는 x
                var high = Mathf.Max(0f, x - right);
                var low = Mathf.Min(height, x - left);
                var (from, to) = i % 2 == 0 ? (high, low) : (low, high);
                path[i * 2] = OnBoard(new Vector2(x - from, top - from));
                path[i * 2 + 1] = OnBoard(new Vector2(x - to, top - to));
            }
            return path;
        }

        void Rub()
        {
            var at = (Vector2)eraser.localPosition;
            for (var i = 0; i < points.Count; i++)
            {
                var off = Quaternion.Inverse(EraserHold) * (points[i] - at);
                if (Mathf.Abs(off.x) < WipeHalf.x && Mathf.Abs(off.y) < WipeHalf.y) wiped[i] = true;
            }
            Show(points.Count);
        }
    }
}
