using System;
using System.Collections.Concurrent;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

namespace FunArKiller.Ads
{
    /// <summary>
    /// AdMob-Callbacks können auf Fremd-Threads kommen → alles über m_MainThread.
    /// AdMob: UMP-Consent (DSGVO) → Init → Rewarded (Revive) + Interstitial (alle n Wellen).
    /// Standardmäßig Googles Test-IDs; echte IDs erst für den Release eintragen.
    /// App-ID gehört in Assets > Google Mobile Ads > Settings.
    /// </summary>
    public class AdsManager : MonoBehaviour
    {
        [SerializeField] string rewardedId = "ca-app-pub-3940256099942544/5224354917";      // Google-Test-ID
        [SerializeField] string interstitialId = "ca-app-pub-3940256099942544/1033173712";  // Google-Test-ID
        [SerializeField, Tooltip("Mindestabstand zwischen Interstitials (s)")] float interstitialCooldown = 90f;

#if HUTAB_ADFREE
        /// <summary>Werbefreier Build (Beta-Tester / eigene Geräte): keine Werbung, kein Consent, Revive gratis.</summary>
        public static readonly bool AdFree = true;
#else
        public static readonly bool AdFree = false;
#endif

        public bool RewardedReady => AdFree || (m_Rewarded != null && m_Rewarded.CanShowAd());

        RewardedAd m_Rewarded;
        InterstitialAd m_Interstitial;
        bool m_Initialized;
        float m_LastInterstitial = -999f;
        readonly ConcurrentQueue<Action> m_MainThread = new();

        void Start()
        {
            if (AdFree)
            {
                Debug.Log("[Ads] werbefreier Build – AdMob wird nicht gestartet");
                return;
            }
            var request = new ConsentRequestParameters();
            ConsentInformation.Update(request, updateError =>
            {
                m_MainThread.Enqueue(() =>
                {
                    if (updateError != null)
                        Debug.LogWarning($"[Ads] Consent-Update fehlgeschlagen: {updateError.Message}");

                    ConsentForm.LoadAndShowConsentFormIfRequired(formError =>
                    {
                        m_MainThread.Enqueue(() =>
                        {
                            if (formError != null)
                                Debug.LogWarning($"[Ads] Consent-Form: {formError.Message}");
                            if (ConsentInformation.CanRequestAds())
                                Initialize();
                        });
                    });
                });
            });

            // Falls Consent aus früherer Sitzung schon vorliegt: sofort starten.
            if (ConsentInformation.CanRequestAds())
                Initialize();
        }

        void Update()
        {
            while (m_MainThread.TryDequeue(out var action))
                action();
        }

        void Initialize()
        {
            if (m_Initialized)
                return;
            m_Initialized = true;
            MobileAds.Initialize(_ => m_MainThread.Enqueue(() =>
            {
                LoadRewarded();
                LoadInterstitial();
            }));
        }

        void LoadRewarded()
        {
            m_Rewarded?.Destroy();
            m_Rewarded = null;
            RewardedAd.Load(rewardedId, new AdRequest(), (ad, error) => m_MainThread.Enqueue(() =>
            {
                if (error != null || ad == null)
                {
                    Debug.LogWarning($"[Ads] Rewarded laden fehlgeschlagen: {error?.GetMessage()}");
                    Invoke(nameof(LoadRewarded), 30f);
                    return;
                }
                m_Rewarded = ad;
                ad.OnAdFullScreenContentClosed += () => m_MainThread.Enqueue(LoadRewarded);
                ad.OnAdFullScreenContentFailed += _ => m_MainThread.Enqueue(LoadRewarded);
            }));
        }

        void LoadInterstitial()
        {
            m_Interstitial?.Destroy();
            m_Interstitial = null;
            InterstitialAd.Load(interstitialId, new AdRequest(), (ad, error) => m_MainThread.Enqueue(() =>
            {
                if (error != null || ad == null)
                {
                    Debug.LogWarning($"[Ads] Interstitial laden fehlgeschlagen: {error?.GetMessage()}");
                    Invoke(nameof(LoadInterstitial), 30f);
                    return;
                }
                m_Interstitial = ad;
                ad.OnAdFullScreenContentClosed += () => m_MainThread.Enqueue(LoadInterstitial);
                ad.OnAdFullScreenContentFailed += _ => m_MainThread.Enqueue(LoadInterstitial);
            }));
        }

        /// <summary>Zeigt ein Rewarded-Ad; onReward kommt nur, wenn die Belohnung verdient wurde.</summary>
        public void ShowRewarded(Action onReward)
        {
            if (AdFree)
            {
                onReward?.Invoke();
                return;
            }
            if (!RewardedReady)
                return;
            m_Rewarded.Show(_ => m_MainThread.Enqueue(onReward));
        }

        public void ShowInterstitial()
        {
            if (AdFree)
                return;
            if (Time.unscaledTime - m_LastInterstitial < interstitialCooldown)
                return;
            if (m_Interstitial == null || !m_Interstitial.CanShowAd())
                return;
            m_LastInterstitial = Time.unscaledTime;
            m_Interstitial.Show();
        }

        /// <summary>Für den Einstellungs-Button "Datenschutz-Optionen" (Pflicht, wenn erforderlich).</summary>
        public bool PrivacyOptionsRequired => !AdFree &&
            ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;

        public void ShowPrivacyOptions() => ConsentForm.ShowPrivacyOptionsForm(_ => { });

        void OnDestroy()
        {
            m_Rewarded?.Destroy();
            m_Interstitial?.Destroy();
        }
    }
}
