using APC.Logistics;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 쓰레기 1개 (2026-12-10 사용자): 다 쉰 알바가 앉았던 자리에 남긴다 (RestArea.DropTrash, 그 자리는 치울 때까지 못 씀).
    /// 플레이어가 `PickupRadius` 안을 지나가면 저절로 주워 `Carried`에 더한다 → 쓰레기통(TrashBinZone)에 버린다.
    /// **M44-5 (규칙 1210)**: 상자를 들고 있으면 줍지 않고, 한 번에 `MaxCarried`(임시)까지. 쓰레기를 들고 있으면 상자를 못 든다 (Interactor.CanPickOrigin).
    /// 든 쓰레기 수는 플레이어 머리 위 글자.
    /// </summary>
    public sealed class RestTrash : MonoBehaviour
    {
        const float PickupRadius = 1.2f; // `임시`
        public const int MaxCarried = 10; // 플레이어가 한 번에 드는 쓰레기 `임시` (M44-5)
        const float LabelHeight = 3.2f;

        static TextMeshPro carriedLabel;

        RestArea area;
        bool picked;

        /// <summary>플레이어가 들고 있는 쓰레기 수 (플레이어 한 명).</summary>
        public static int Carried { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Carried = 0;
            carriedLabel = null;
        }

        internal static RestTrash Spawn(RestArea area, GameObject model, Vector3 position, float scale)
        {
            var go = Instantiate(model, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * model.transform.rotation);
            go.name = "RestTrash";
            go.transform.localScale = model.transform.localScale * scale;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var piece = go.AddComponent<RestTrash>();
            piece.area = area;
            go.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f, 6, 0.5f).SetLink(go);
            return piece;
        }

        void Update()
        {
            if (picked || CashCollector.All.Count == 0) return;
            var player = CashCollector.All[0];
            if (Carried >= MaxCarried) return;
            var stack = player.GetComponent<CarryStack>();
            if (stack != null && stack.Count.CurrentValue > 0) return; // 상자를 든 채로는 안 주움
            var offset = player.transform.position - transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude > PickupRadius * PickupRadius) return;

            picked = true;
            if (area != null) area.Remove(this);
            SetCarried(Carried + 1);
            transform.DOKill();
            transform.DOJump(player.CatchPoint, 1f, 1, 0.3f).SetLink(gameObject);
            transform.DOScale(0f, 0.3f).SetEase(Ease.InQuad).SetLink(gameObject).OnComplete(() => Destroy(gameObject));
        }

        /// <summary>든 쓰레기를 모두 버렸다 (쓰레기통).</summary>
        public static void ClearCarried() => SetCarried(0);

        static void SetCarried(int value)
        {
            Carried = value;
            if (CashCollector.All.Count == 0) return;
            if (carriedLabel == null) carriedLabel = BuildLabel(CashCollector.All[0].transform);
            carriedLabel.text = $"쓰레기 {value}";
            carriedLabel.gameObject.SetActive(value > 0);
            if (value > 0)
            {
                carriedLabel.transform.DOKill(true);
                carriedLabel.transform.DOPunchScale(Vector3.one * 0.25f, 0.2f, 6, 0.5f).SetLink(carriedLabel.gameObject);
            }
        }

        static TextMeshPro BuildLabel(Transform player)
        {
            var label = new GameObject("CarriedTrash").AddComponent<TextMeshPro>();
            label.transform.SetParent(player, false);
            label.transform.localPosition = Vector3.up * LabelHeight;
            var font = Core.GameManager.Instance.Database.Logistics.ScanFont;
            if (font != null) label.font = font;
            label.fontSize = 5f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.color = new Color(0.55f, 0.85f, 0.35f);
            label.outlineWidth = 0.2f;
            label.outlineColor = Color.black;
            label.gameObject.AddComponent<UI.Billboard>();
            return label;
        }
    }
}
