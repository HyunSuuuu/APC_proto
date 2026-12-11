using System.IO;
using APC.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace APC.EditorTools
{
    /// <summary>
    /// 휴게실 쓰레기 캡슐 토스트(RestTrashToast)를 HUD Canvas에 **가로 `Landscape` · 세로 `Portrait`** 하이어라키로 만들고
    /// 프리팹 `Assets/Prefabs/UI/RestTrashToast.prefab`으로 저장 · 연결한다 (2026-12-11 사용자). 이미 있으면 지우고 다시 만든다.
    /// 크기는 샘플 54px 기준 × (높이 / 54) — 가로 높이 96, 세로 120 `임시`. 만든 뒤 위치 · 크기는 씬에서 손으로.
    /// 메뉴: APC/UI/Build Rest Trash Toast
    /// </summary>
    public static class RestTrashToastBuilder
    {
        const string PrefabPath = "Assets/Prefabs/UI/RestTrashToast.prefab";
        const float LandscapeHeight = 96f;
        const float PortraitHeight = 120f;
        const float LeftMargin = 24f;

        [MenuItem("APC/UI/Build Rest Trash Toast")]
        public static void BuildInActiveScene()
        {
            Canvas canvas = null;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (c.name == "HUD Canvas") canvas = c;
            }
            if (canvas == null)
            {
                Debug.LogError("[RestTrashToastBuilder] HUD Canvas를 찾지 못했습니다.");
                return;
            }

            var existing = canvas.transform.Find("RestTrashToast");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            var tmp = canvas.GetComponentInChildren<TMP_Text>(true);
            var font = tmp != null && tmp.font != null ? tmp.font : TMP_Settings.defaultFontAsset;
            var glow = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Resources/HUD_Glow.png");
            var close = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Resources/HUD_IconClose.png");
            Sprite icon = null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Breakroom/YellowCausion.png"))
            {
                if (asset is Sprite sprite) icon = sprite;
            }

            // 루트 = 판단 (늘 켜짐, HUD 맨 앞)
            var root = New("RestTrashToast", canvas.transform);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.sizeDelta = Vector2.zero;
            root.SetAsLastSibling();
            var toast = root.gameObject.AddComponent<RestTrashToast>();

            var so = new SerializedObject(toast);
            BuildView(so.FindProperty("landscape"), "Landscape", root, LandscapeHeight, font, glow, close, icon);
            BuildView(so.FindProperty("portrait"), "Portrait", root, PortraitHeight, font, glow, close, icon);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayer(root, canvas.gameObject.layer);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath)!);
            PrefabUtility.SaveAsPrefabAssetAndConnect(root.gameObject, PrefabPath, InteractionMode.AutomatedAction);
            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            Selection.activeGameObject = root.gameObject;
            Debug.Log($"[RestTrashToastBuilder] {PrefabPath} 만듦 · HUD Canvas에 배치 (씬 저장은 직접)");
        }

        static void BuildView(SerializedProperty view, string name, Transform parent, float height, TMP_FontAsset font, Sprite glowSprite, Sprite closeSprite, Sprite iconSprite)
        {
            var k = height / 54f;          // 샘플 54px 기준 배율
            var border = 3f * k;
            var inner = height - border * 2f;

            var root = New(name, parent);
            root.anchorMin = root.anchorMax = new Vector2(0f, 0.5f);
            root.pivot = new Vector2(0f, 0.5f);
            root.anchoredPosition = new Vector2(LeftMargin, 0f);
            root.sizeDelta = new Vector2(height, height);
            var group = root.gameObject.AddComponent<CanvasGroup>();

            // 글로우 (Sliced — 정사각이면 원, 늘이면 캡슐)
            var glowInset = -height * 0.21f;
            var glow = Stretch(New("Glow", root), glowInset).gameObject.AddComponent<Image>();
            glow.sprite = glowSprite;
            glow.type = Image.Type.Sliced;
            glow.pixelsPerUnitMultiplier = 64f / (height - glowInset * 2f);
            glow.color = new Color(0.98f, 0.75f, 0.14f, 0.8f);
            glow.raycastTarget = false;

            // 퍼지는 고리 (접힘만)
            var ring = Square(New("Ring", root), height * 0.5f, height).gameObject.AddComponent<UIShape>();
            ring.Setup(UIShape.Kind.Ring, new Color(0.98f, 0.75f, 0.14f, 0.85f), Color.clear, 0f, 0f);
            ring.RingWidth = 2.5f * k;

            // 아래 단단한 그림자 (샘플 0 3px 0)
            var shadowRect = Stretch(New("Shadow", root), 0f);
            shadowRect.anchoredPosition = new Vector2(0f, -3f * k);
            var shadow = shadowRect.gameObject.AddComponent<UIShape>();
            shadow.Setup(UIShape.Kind.RoundRect, new Color(0.6f, 0.2f, 0.07f), Color.clear, 0f, height * 0.5f);

            // 흰 테두리 = 누르는 곳
            var borderRect = Stretch(New("Border", root), 0f);
            var borderShape = borderRect.gameObject.AddComponent<UIShape>();
            borderShape.Setup(UIShape.Kind.RoundRect, Color.white, Color.clear, 0f, height * 0.5f);
            borderShape.raycastTarget = true;
            var body = borderRect.gameObject.AddComponent<Button>();
            body.transition = Selectable.Transition.None;

            // 그라데이션 바탕 = 마스크 (광택 · 글자 · X를 캡슐 안에 자름)
            var fill = Stretch(New("Fill", root), border);
            var fillShape = fill.gameObject.AddComponent<UIShape>();
            fillShape.Setup(UIShape.Kind.RoundRect, Color.white, Color.clear, 0f, height * 0.5f - border);
            var gradient = fill.gameObject.AddComponent<UIVerticalGradient>();
            gradient.SetColors(new Color(0.984f, 0.749f, 0.141f), new Color(0.918f, 0.345f, 0.047f));
            fill.gameObject.AddComponent<Mask>();

            // 지나가는 광택 (25° 기운 흰 띠)
            var glintRect = Square(New("Glint", fill), 0f, 16f * k);
            glintRect.sizeDelta = new Vector2(16f * k, height * 1.5f);
            glintRect.localRotation = Quaternion.Euler(0f, 0f, -25f);
            var glint = glintRect.gameObject.AddComponent<Image>();
            glint.sprite = glowSprite;
            glint.raycastTarget = false;
            glint.enabled = false;

            // 상태 아이콘 (원 가운데)
            var icon = Square(New("Icon", fill), inner * 0.5f, height * 0.6f).gameObject.AddComponent<Image>();
            icon.sprite = iconSprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            // 제목 · 부제 (아이콘 칸 뒤 2px)
            var textBox = New("Text", fill);
            textBox.anchorMin = textBox.anchorMax = new Vector2(0f, 0.5f);
            textBox.pivot = new Vector2(0f, 0.5f);
            textBox.anchoredPosition = new Vector2(inner + 2f * k, 0f);
            textBox.sizeDelta = new Vector2(1000f, inner); // 넓게 — 캡슐 마스크가 자름
            var textGroup = textBox.gameObject.AddComponent<CanvasGroup>();
            textGroup.alpha = 0f;
            var title = Label(textBox, "Title", 14f * k, 1f, 0.52f, "휴게실 쓰레기 0/50", font);
            var sub = Label(textBox, "Sub", 11f * k, 0.88f, 0.1f, "쓰레기를 치워 주세요", font);

            // 원형 X — 오른쪽 반원과 같은 중심, 조금 작게
            var diameter = inner - height * 0.166f;
            var closeRect = New("Close", fill);
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 0.5f);
            closeRect.pivot = new Vector2(0.5f, 0.5f);
            closeRect.anchoredPosition = new Vector2(-inner * 0.5f, 0f);
            closeRect.sizeDelta = new Vector2(diameter, diameter);
            var closeShape = closeRect.gameObject.AddComponent<UIShape>();
            closeShape.Setup(UIShape.Kind.Circle, new Color(0f, 0f, 0f, 0.25f), Color.clear, 0f, 0f);
            closeShape.raycastTarget = true;
            var closeButton = closeRect.gameObject.AddComponent<Button>();
            closeButton.transition = Selectable.Transition.None;
            var glyphRect = New("X", closeRect);
            glyphRect.sizeDelta = Vector2.one * diameter * 0.45f;
            var glyph = glyphRect.gameObject.AddComponent<Image>();
            glyph.sprite = closeSprite;
            glyph.raycastTarget = false;
            closeRect.gameObject.SetActive(false);

            view.FindPropertyRelative("root").objectReferenceValue = root;
            view.FindPropertyRelative("group").objectReferenceValue = group;
            view.FindPropertyRelative("body").objectReferenceValue = body;
            view.FindPropertyRelative("shadow").objectReferenceValue = shadow;
            view.FindPropertyRelative("fill").objectReferenceValue = fill;
            view.FindPropertyRelative("gradient").objectReferenceValue = gradient;
            view.FindPropertyRelative("glow").objectReferenceValue = glow;
            view.FindPropertyRelative("ring").objectReferenceValue = ring;
            view.FindPropertyRelative("glint").objectReferenceValue = glint;
            view.FindPropertyRelative("icon").objectReferenceValue = icon;
            view.FindPropertyRelative("textBox").objectReferenceValue = textBox;
            view.FindPropertyRelative("textGroup").objectReferenceValue = textGroup;
            view.FindPropertyRelative("title").objectReferenceValue = title;
            view.FindPropertyRelative("sub").objectReferenceValue = sub;
            view.FindPropertyRelative("close").objectReferenceValue = closeButton;
        }

        static RectTransform New(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        static RectTransform Stretch(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * inset;
            rect.offsetMax = -Vector2.one * inset;
            return rect;
        }

        // 왼쪽 가운데 기준 정사각 (center = 왼쪽 끝에서 가운데까지)
        static RectTransform Square(RectTransform rect, float center, float size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(center, 0f);
            rect.sizeDelta = new Vector2(size, size);
            return rect;
        }

        static TextMeshProUGUI Label(RectTransform parent, string name, float size, float alpha, float anchorY, string text, TMP_FontAsset font)
        {
            var rect = New(name, parent);
            rect.anchorMin = new Vector2(0f, anchorY);
            rect.anchorMax = new Vector2(1f, anchorY + 0.38f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = FontStyles.Bold;
            label.color = new Color(1f, 1f, 1f, alpha);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.raycastTarget = false;
            return label;
        }

        static void SetLayer(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            foreach (Transform child in root) SetLayer(child, layer);
        }
    }
}
