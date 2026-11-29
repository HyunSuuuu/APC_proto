using APC.Core;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;

namespace APC.Economy
{
    /// <summary>
    /// 사무실(사장실) 투명 저금통 (M28-1, 기획 발표 PPT): **장 확장 발판에 넣은 돈**(SiteExpansion.Pad.Paid)만큼 지폐 층이 **3단계**(`EconomyConfig.piggyStepCount`)로 차오른다
    /// (`layers`가 있으면 층을 켜고, 없으면 `fill` 높이). 가득 = 확장 비용. 장이 넓어지면 비워진다. 돈이 들어올 때마다 통이 살짝 튄다.
    /// 옛 (M26 이전): 이번 파트 주운 돈 → 정산 때 비움.
    /// </summary>
    public sealed class PiggyBankView : MonoBehaviour
    {
        [SerializeField, Tooltip("동전 층 (y 크기로 높이 조절, 피벗은 바닥). layers가 있으면 쓰지 않는다")] Transform fill;
        [SerializeField, Tooltip("지폐 층 (아래부터, 단계 수만큼). 있으면 단계만큼 켠다 (모델이 찌그러지지 않게)")] GameObject[] layers;
        [SerializeField, Tooltip("튀는 대상 (유리 통)")] Transform jar;
        [SerializeField] TMP_Text amountLabel;
        [SerializeField, Min(0.01f), Tooltip("가득 찼을 때 동전 층 높이 (y 크기)")] float fullHeight = 1f;

        int lastStep = -1;
        int lastAmount;

        void Start()
        {
            if (HasLayers) foreach (var layer in layers) layer.SetActive(false);
            else fill.localScale = new Vector3(fill.localScale.x, 0f, fill.localScale.z);
            lastAmount = -1;
        }

        void Update()
        {
            var pad = Site.SiteExpansion.Instance != null ? Site.SiteExpansion.Instance.Pad : null;
            var amount = pad != null ? pad.Paid : 0;
            if (amount != lastAmount) Refresh(amount, pad != null ? Mathf.Max(1, pad.Cost) : 1);
        }

        void Refresh(int amount, int full)
        {
            if (amountLabel != null) amountLabel.text = amount > 0 ? amount.ToString("N0") : "";

            var steps = GameManager.Instance.Database.Economy.PiggyStepCount;
            var step = amount <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt((float)amount / full * steps), 1, steps);

            if (step != lastStep)
            {
                lastStep = step;
                if (HasLayers) ShowLayers(step * layers.Length / steps);
                else
                {
                    fill.DOKill();
                    fill.DOScaleY(fullHeight * step / steps, 0.3f).SetEase(Ease.OutBack).SetLink(gameObject);
                }
            }

            if (amount > lastAmount && lastAmount >= 0 && jar != null)
            {
                jar.DOKill(true);
                jar.DOPunchScale(new Vector3(0.08f, -0.06f, 0.08f), 0.25f, 6, 0.5f).SetLink(gameObject);
            }
            lastAmount = amount;
        }

        bool HasLayers => layers != null && layers.Length > 0;

        /// <summary>아래부터 count층을 켠다. 새로 켜지는 층은 팝.</summary>
        void ShowLayers(int count)
        {
            for (var i = 0; i < layers.Length; i++)
            {
                var on = i < count;
                if (on == layers[i].activeSelf) continue;
                layers[i].SetActive(on);
                if (!on) continue;
                var t = layers[i].transform;
                t.DOKill(true);
                t.DOPunchScale(Vector3.one * 0.2f, 0.3f, 6, 0.5f).SetLink(gameObject);
            }
        }
    }
}
