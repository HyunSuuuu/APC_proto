using System;

namespace APC.Ads
{
    /// <summary>보상형 광고 SDK 추상화 인터페이스.</summary>
    public interface IAdProvider
    {
        bool IsRewardedReady(string placementId);
        void LoadRewarded(string placementId);
        void ShowRewarded(string placementId, Action onRewarded, Action<string> onFailed);
    }
}
