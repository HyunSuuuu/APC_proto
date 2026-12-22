using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace APC.UI
{
    /// <summary>월드 글자(수량, 이름 등)가 항상 카메라를 향하게 한다.</summary>
    public sealed class Billboard : MonoBehaviour
    {
        Transform cameraTransform;
        Vector3 basePosition; // 부모 로컬 — 당기기 전 자리
        float pull;

        // 서로 겹치지 않게 미는 글자들 (KeepApart). 직교 카메라라 줌은 상관없고, 글자 폭 · 시점 회전 · 선반 이동만 자리를 바꾼다 → 매 프레임 안 풀고 0.2초마다
        const float SpreadInterval = 0.2f;
        const float SpreadGap = 0.12f;  // 글자 사이 (m) `임시`
        const float NudgeSpeed = 8f;    // 밀려나는 빠르기 (초당 m) `임시`
        static readonly List<Billboard> apart = new();
        static readonly List<Billboard> shown = new();
        static readonly List<Rect> boxes = new();
        static float nextSpread;
        TMP_Text label;
        Vector2 nudge; // 화면 오른쪽 · 위로 민 거리 (m)
        Vector2 nudgeGoal;

        /// <summary>
        /// 놓인 자리에서 카메라 쪽으로 이만큼(m) 당겨 그린다 — 높이 쌓인 상자에 가리지 않게 (보관 수량 글자, 2026-12-09 `임시`).
        /// 정사영 카메라라 크기는 그대로.
        /// </summary>
        public float PullToCamera
        {
            get => pull;
            set
            {
                if (pull <= 0f) basePosition = transform.localPosition;
                pull = value;
                if (pull <= 0f) transform.localPosition = basePosition;
            }
        }

        /// <summary>놓인 높이(부모 로컬 y)를 바꾼다 — 당기는 중이면 transform을 직접 옮겨도 다음 프레임에 옛 자리로 돌아간다 (선반 강화 뒤 용량 글자가 1단계 높이에 남던 버그, 2026-12-13).</summary>
        public void SetHeight(float y)
        {
            if (pull <= 0f) basePosition = transform.localPosition;
            basePosition.y = y;
            if (pull <= 0f) transform.localPosition = basePosition;
        }

        /// <summary>이 글자를 다른 KeepApart 글자와 화면에서 겹치지 않게 민다 (선반 · 파레트 용량, 2026-12-14 사용자). PullToCamera와 같이 쓴다.</summary>
        public void KeepApart(TMP_Text text)
        {
            if (label == null) apart.Add(this);
            label = text;
        }

        void OnDestroy() => apart.Remove(this);

        static void Spread(Transform cam)
        {
            shown.Clear();
            boxes.Clear();
            foreach (var board in apart)
            {
                board.nudgeGoal = Vector2.zero;
                if (!board.isActiveAndEnabled || !board.label.enabled || string.IsNullOrEmpty(board.label.text)) continue;
                var bounds = board.label.textBounds;
                var scale = board.transform.lossyScale;
                var size = new Vector2(bounds.size.x * scale.x + SpreadGap, bounds.size.y * scale.y + SpreadGap);
                var anchor = board.Anchor;
                var center = new Vector2(Vector3.Dot(anchor, cam.right) + bounds.center.x * scale.x, Vector3.Dot(anchor, cam.up) + bounds.center.y * scale.y);
                board.nudgeGoal = -center;
                shown.Add(board);
                boxes.Add(new Rect(center - size * 0.5f, size));
            }
            Separate(boxes);
            for (var i = 0; i < shown.Count; i++) shown[i].nudgeGoal += boxes[i].center;
        }

        /// <summary>겹친 네모를 적게 겹친 쪽 축으로 반씩 밀어낸다. 순서 · 자리가 같으면 결과도 같다 (떨리지 않음).</summary>
        public static void Separate(List<Rect> rects)
        {
            // shortcut: 모든 쌍 비교, 글자가 수백 개로 늘면 화면 칸으로 나눠 비교
            for (var pass = 0; pass < 16; pass++)
            {
                var moved = false;
                for (var i = 0; i < rects.Count; i++)
                for (var k = i + 1; k < rects.Count; k++)
                {
                    var a = rects[i];
                    var b = rects[k];
                    var x = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
                    var y = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                    if (x <= 0.001f || y <= 0.001f) continue;
                    var push = x < y
                        ? new Vector2(a.center.x < b.center.x ? x : -x, 0f) * 0.5f
                        : new Vector2(0f, a.center.y < b.center.y ? y : -y) * 0.5f;
                    a.center -= push;
                    b.center += push;
                    rects[i] = a;
                    rects[k] = b;
                    moved = true;
                }
                if (!moved) return;
            }
        }

        Vector3 Anchor => transform.parent != null ? transform.parent.TransformPoint(basePosition) : basePosition;

        void LateUpdate()
        {
            if (label != null && !label.enabled) return; // 줌아웃 때 숨긴 용량 글자
            if (cameraTransform == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                cameraTransform = cam.transform;
            }
            transform.rotation = cameraTransform.rotation;
            if (pull <= 0f) return;
            var position = Anchor - cameraTransform.forward * pull;
            if (label != null)
            {
                if (Time.unscaledTime >= nextSpread)
                {
                    nextSpread = Time.unscaledTime + SpreadInterval;
                    Spread(cameraTransform);
                }
                nudge = Vector2.MoveTowards(nudge, nudgeGoal, NudgeSpeed * Time.unscaledDeltaTime);
                position += cameraTransform.right * nudge.x + cameraTransform.up * nudge.y;
            }
            transform.position = position;
        }
    }
}
