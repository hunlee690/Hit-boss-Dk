using HitBoss.Authentication;
using HitBoss.Currency;
using Unity.Services.LevelPlay;
using UnityEngine;

namespace HitBoss.Ads
{
    [DisallowMultipleComponent]
    public sealed class LevelPlayAdsManager : MonoBehaviour
    {
        public static LevelPlayAdsManager Instance { get; private set; }

        [Header("LevelPlay Dashboard IDs")]
        [SerializeField] string androidAppKey;
        [SerializeField] string bannerAdUnitId;
        [SerializeField] string interstitialAdUnitId;
        [SerializeField] string rewardedGemAdUnitId;
        [SerializeField] bool consentGranted;
        [Header("Rewards")]
        [SerializeField, Min(1)] int gemsPerReward = 5;

        public bool Ready => rewardedAd != null && rewardedAd.IsAdReady();
        public string Status { get; private set; } = "Ads are not configured.";
        LevelPlayBannerAd bannerAd;
        LevelPlayInterstitialAd interstitialAd;
        LevelPlayRewardedAd rewardedAd;
        bool rewardGrantedThisShow;
        bool startupInterstitialPending = true;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void Start()
        {
            if (string.IsNullOrWhiteSpace(androidAppKey)) return;
            LevelPlayPrivacySettings.SetGDPRConsent(consentGranted);
            LevelPlay.OnInitSuccess += OnInitialized;
            LevelPlay.OnInitFailed += OnInitializationFailed;
            string playerId = AuthenticationManager.Instance?.PlayerId;
            LevelPlay.Init(androidAppKey, string.IsNullOrWhiteSpace(playerId) ? null : playerId);
            Status = "Preparing ads...";
        }

        void OnInitialized(LevelPlayConfiguration configuration)
        {
            if (!string.IsNullOrWhiteSpace(bannerAdUnitId))
            {
                var bannerConfig = new LevelPlayBannerAd.Config.Builder()
                    .SetSize(LevelPlayAdSize.BANNER)
                    .SetPosition(LevelPlayBannerPosition.BottomCenter)
                    .SetDisplayOnLoad(true)
                    .SetRespectSafeArea(true)
                    .Build();
                bannerAd = new LevelPlayBannerAd(bannerAdUnitId, bannerConfig);
                bannerAd.OnAdLoaded += OnBannerLoaded;
                bannerAd.OnAdLoadFailed += OnBannerLoadFailed;
                bannerAd.LoadAd();
            }

            if (!string.IsNullOrWhiteSpace(interstitialAdUnitId))
            {
                interstitialAd = new LevelPlayInterstitialAd(interstitialAdUnitId);
                interstitialAd.OnAdLoaded += OnInterstitialLoaded;
                interstitialAd.OnAdLoadFailed += OnInterstitialLoadFailed;
                interstitialAd.OnAdDisplayFailed += OnInterstitialDisplayFailed;
                interstitialAd.OnAdClosed += OnInterstitialClosed;
                interstitialAd.LoadAd();
            }

            if (!string.IsNullOrWhiteSpace(rewardedGemAdUnitId))
            {
                rewardedAd = new LevelPlayRewardedAd(rewardedGemAdUnitId);
                rewardedAd.OnAdLoaded += OnLoaded;
                rewardedAd.OnAdLoadFailed += OnLoadFailed;
                rewardedAd.OnAdDisplayFailed += OnDisplayFailed;
                rewardedAd.OnAdRewarded += OnRewarded;
                rewardedAd.OnAdClosed += OnClosed;
                rewardedAd.LoadAd();
            }
        }

        public void ShowMatchEndInterstitial()
        {
            if (interstitialAd == null || !interstitialAd.IsAdReady()) return;
            interstitialAd.ShowAd("match_end");
        }

        public void ShowRewardedGems()
        {
            if (rewardedAd == null || !rewardedAd.IsAdReady())
            {
                Status = "Ad is still loading. Try again shortly.";
                rewardedAd?.LoadAd();
                return;
            }
            rewardGrantedThisShow = false;
            rewardedAd.ShowAd();
        }

        public void SetConsent(bool granted)
        {
            consentGranted = granted;
            LevelPlayPrivacySettings.SetGDPRConsent(granted);
        }

        void OnLoaded(LevelPlayAdInfo info) => Status = "Rewarded ad ready.";
        void OnLoadFailed(LevelPlayAdError error) => Status = "Ad unavailable. Please try again later.";
        void OnDisplayFailed(LevelPlayAdInfo info, LevelPlayAdError error)
        {
            Status = "Ad could not be shown.";
            rewardedAd?.LoadAd();
        }
        void OnBannerLoaded(LevelPlayAdInfo info) { }
        void OnBannerLoadFailed(LevelPlayAdError error) => Debug.LogWarning("[Ads] Banner failed to load: " + error);
        void OnInterstitialLoaded(LevelPlayAdInfo info)
        {
            if (!startupInterstitialPending) return;
            startupInterstitialPending = false;
            interstitialAd?.ShowAd("app_launch");
        }
        void OnInterstitialLoadFailed(LevelPlayAdError error) => Debug.LogWarning("[Ads] Interstitial failed to load: " + error);
        void OnInterstitialDisplayFailed(LevelPlayAdInfo info, LevelPlayAdError error)
        {
            Debug.LogWarning("[Ads] Interstitial failed to display: " + error);
            interstitialAd?.LoadAd();
        }
        void OnInterstitialClosed(LevelPlayAdInfo info) => interstitialAd?.LoadAd();
        void OnRewarded(LevelPlayAdInfo info, LevelPlayReward reward)
        {
            if (rewardGrantedThisShow) return;
            rewardGrantedThisShow = true;
            CloudEconomyService.Instance?.GrantRewardedGems(gemsPerReward);
            Status = "+" + gemsPerReward + " gems";
        }
        void OnClosed(LevelPlayAdInfo info) => rewardedAd?.LoadAd();
        void OnInitializationFailed(LevelPlayInitError error) => Status = "Ads could not initialize.";

        void OnDestroy()
        {
            LevelPlay.OnInitSuccess -= OnInitialized;
            LevelPlay.OnInitFailed -= OnInitializationFailed;
            if (rewardedAd != null)
            {
                rewardedAd.OnAdLoaded -= OnLoaded;
                rewardedAd.OnAdLoadFailed -= OnLoadFailed;
                rewardedAd.OnAdDisplayFailed -= OnDisplayFailed;
                rewardedAd.OnAdRewarded -= OnRewarded;
                rewardedAd.OnAdClosed -= OnClosed;
                rewardedAd.Dispose();
            }
            if (bannerAd != null)
            {
                bannerAd.OnAdLoaded -= OnBannerLoaded;
                bannerAd.OnAdLoadFailed -= OnBannerLoadFailed;
                bannerAd.Dispose();
            }
            if (interstitialAd != null)
            {
                interstitialAd.OnAdLoaded -= OnInterstitialLoaded;
                interstitialAd.OnAdLoadFailed -= OnInterstitialLoadFailed;
                interstitialAd.OnAdDisplayFailed -= OnInterstitialDisplayFailed;
                interstitialAd.OnAdClosed -= OnInterstitialClosed;
                interstitialAd.Dispose();
            }
            if (Instance == this) Instance = null;
        }
    }
}
