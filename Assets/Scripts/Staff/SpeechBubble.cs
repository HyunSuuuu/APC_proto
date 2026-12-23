using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>퇴근하는 알바의 한마디 (성 맵, 2026-12-24 사용자). 한 번에 최대 3개, 2.5초. 줌아웃하면 숨긴다. 대사는 `CannonShow` Inspector.</summary>
    public sealed class SpeechBubble : MonoBehaviour
    {
        const int Max = 3;
        const float Seconds = 2.5f;
        const float FontSize = 26f;

        static readonly List<SpeechBubble> Showing = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Showing.Clear();

        Transform speaker;
        Canvas canvas;
        float until;

        /// <summary>말한다. 이미 3명이 말하고 있으면 false.</summary>
        public static bool Say(Transform speaker, string line, Transform parent)
        {
            if (Showing.Count >= Max) return false;
            var rect = ForkliftWaitBubble.Build(parent, "SpeechBubble", out var bubble, out var text);
            text.fontSize = FontSize;
            text.text = line = TwoLines(line);
            bubble.rectTransform.sizeDelta = text.GetPreferredValues(line) + new Vector2(36f, 24f);
            bubble.rectTransform.pivot = new Vector2(0.5f, 0f);
            bubble.rectTransform.anchoredPosition = Vector2.down * 26f; // 위로 자란다 — 꼬리는 그대로
            var view = rect.gameObject.AddComponent<SpeechBubble>();
            view.speaker = speaker;
            view.canvas = rect.GetComponent<Canvas>();
            view.until = Time.time + Seconds;
            Showing.Add(view);
            view.LateUpdate();
            return true;
        }

        /// <summary>긴 말은 가운데에 가장 가까운 띄어쓰기에서 두 줄로 (세로 화면 폭).</summary>
        static string TwoLines(string line)
        {
            if (line.Length <= 10) return line;
            var best = -1;
            for (var i = 0; i < line.Length; i++)
                if (line[i] == ' ' && (best < 0 || Mathf.Abs(i - line.Length / 2) < Mathf.Abs(best - line.Length / 2))) best = i;
            return best < 0 ? line : line.Remove(best, 1).Insert(best, "\n");
        }

        void OnDestroy() => Showing.Remove(this);

        void LateUpdate()
        {
            if (speaker == null || !speaker.gameObject.activeSelf || Time.time >= until)
            {
                Destroy(gameObject);
                return;
            }
            canvas.enabled = speaker.localScale.x > 0f && !Cameras.CameraRig.Instance.ZoomedOut.CurrentValue; // 포신 안에서는 안 보인다
            transform.position = speaker.position + Vector3.up * Core.GameManager.Instance.Database.Logistics.ScanIndicatorHeight;
            if (Camera.main != null) transform.rotation = Camera.main.transform.rotation;
        }
    }
}
