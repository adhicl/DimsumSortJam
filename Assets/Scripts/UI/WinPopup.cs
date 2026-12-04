using System;
using System.Collections;
using Commons;
using Controllers;
using DG.Tweening;
using Ricimi;
using TMPro;
using UnityEngine;


namespace UI
{
    /// <summary>
    /// The end of a won level, in three beats. The top - coin pill, trumpets, the "Level N
    /// Complete!" ribbon and the crown - stays up throughout; the middle changes:
    /// 1. Celebration - confetti as the ribbon and crown arrive.
    /// 2. Collection - how far the level moved each jajanan (<see cref="CollectionProgressPanel"/>).
    ///    Full bars pay out by themselves into the coin pill; it moves on by itself when done.
    ///    Skipped when nothing moved.
    /// 3. Rewards - the coins and the star, with the double-coins ad offer and Continue.
    /// Claiming pays the coins into the save and goes Home, where <see cref="HomeScene"/> flies
    /// the coins and star into their pills.
    /// </summary>
    public class WinPopup : MonoBehaviour, UI.Juice.IOwnsRevealAnimation
    {
        private GameSetting _gameSetting;

        [SerializeField] TextMeshProUGUI coinText;
        [SerializeField] TextMeshProUGUI lifeText;
        [SerializeField] Transform buttonDoubleClaim;
        [SerializeField] Transform buttonClaim;

        [Header("Reward")]
        [Tooltip("Coins paid by Continue. Watching the ad pays twice this.")]
        [SerializeField] private int rewardCoins = 40;

        [Header("Reveal - shown one after another")]
        [Tooltip("Slid in from the screen edges as the popup opens.")]
        [SerializeField] private RectTransform trumpetsLeft;
        [SerializeField] private RectTransform trumpetsRight;

        [Tooltip("Title ribbon with its wings and rainbow. Scaled as one, so its own idle animation keeps running.")]
        [SerializeField] private RectTransform header;
        [Tooltip("The ribbon's text; set to \"Level N Complete!\".")]
        [SerializeField] private TextMeshProUGUI titleLabel;
        [SerializeField] private RectTransform crown;
        [SerializeField] private RectTransform gift;

        [Tooltip("The coin + amount row under the gift. Counts up from 0.")]
        [SerializeField] private RectTransform rewardRow;
        [SerializeField] private TextMeshProUGUI rewardLabel;

        [Tooltip("The star + amount row beside the coins. Hidden when the win paid no star " +
                 "(a level replayed after quitting on this screen).")]
        [SerializeField] private RectTransform starRow;
        [SerializeField] private TextMeshProUGUI starLabel;

        [Tooltip("Wrappers around the two buttons - animated instead of the buttons themselves, " +
                 "whose Animator and ad gate own their scale and alpha.")]
        [SerializeField] private CanvasGroup doubleHolder;
        [SerializeField] private CanvasGroup continueHolder;

        [SerializeField] private ParticleSystem confetti;

        [Tooltip("Seconds between the double-coins button appearing and Continue appearing.")]
        [SerializeField] private float continueDelay = 1.2f;

        [Tooltip("Seconds the celebration holds before the collection (or the rewards) come in.")]
        [SerializeField] private float celebrationHold = 0.9f;

        [Tooltip("Under the reward rows: progress toward the decor the player is saving stars for. " +
                 "Hidden when there is no goal.")]
        [SerializeField] private TextMeshProUGUI goalLabel;
        [Tooltip("The Continue button's label: reads 'Next Level' while levels chain toward a goal.")]
        [SerializeField] private TextMeshProUGUI continueLabel;

        [Header("Collection")]
        [Tooltip("The middle of the screen during the collection step. Skipped when the level moved no jajanan.")]
        [SerializeField] private CollectionProgressPanel collectionPanel;

        private readonly RewardOffer _offer = new RewardOffer(GameAnalytics.PlacementDoubleReward);

        private Sequence _reveal;
        private Tween _pulse;
        private int _stars;
        private Vector2 _coinRowHome;
        private int _shownGold;

        private void Start()
        {
            _gameSetting = GameController.Instance.GameSetting;
            _stars = GameController.Instance.WinStars;
            if (titleLabel != null) titleLabel.text = $"Level {_gameSetting.currentLevel + 1} Complete!";
            _shownGold = _gameSetting.totalGold;
            coinText.text = $"{_shownGold:N0}";
            if (collectionPanel != null) collectionPanel.gameObject.SetActive(false);
            lifeText.text = $"{Settings.GetTimeFormat(_gameSetting.lifeTimer)}";
            SetupGoal();
            PlayReveal();
        }

        private void OnDestroy()
        {
            _reveal?.Kill();
            _pulse?.Kill();
            _offer.Dismissed();
        }

        /// <summary>
        /// Brings the screen in piece by piece: trumpets, title, crown, gift, the coin count,
        /// then the double-coins offer, and only after a beat the plain Continue. Every piece is
        /// optional, so a scene with an older copy of the popup still works.
        /// </summary>
        private void PlayReveal()
        {
            // Hide everything first, in this frame, so nothing flashes at full size before the
            // sequence gets to it.
            Vector2 leftHome = trumpetsLeft != null ? trumpetsLeft.anchoredPosition : Vector2.zero;
            Vector2 rightHome = trumpetsRight != null ? trumpetsRight.anchoredPosition : Vector2.zero;
            Vector2 crownHome = crown != null ? crown.anchoredPosition : Vector2.zero;

            if (trumpetsLeft != null) trumpetsLeft.anchoredPosition = leftHome + new Vector2(-450f, 0f);
            if (trumpetsRight != null) trumpetsRight.anchoredPosition = rightHome + new Vector2(450f, 0f);
            SetScale(header, 0f);
            SetScale(crown, 0f);
            SetScale(gift, 0f);
            SetScale(rewardRow, 0f);
            SetScale(starRow, 0f);
            if (rewardLabel != null) rewardLabel.text = "0";
            Hide(doubleHolder);
            Hide(continueHolder);
            if (confetti != null) confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            _reveal = DOTween.Sequence().SetLink(gameObject);

            // The popup's own open animation takes a third of a second; start just under it.
            float t = 0.15f;
            if (trumpetsLeft != null)
                _reveal.Insert(t, trumpetsLeft.DOAnchorPos(leftHome, 0.45f).SetEase(Ease.OutBack));
            if (trumpetsRight != null)
                _reveal.Insert(t, trumpetsRight.DOAnchorPos(rightHome, 0.45f).SetEase(Ease.OutBack));

            t += 0.15f;
            if (header != null)
            {
                _reveal.Insert(t, header.DOScale(1f, 0.5f).SetEase(Ease.OutBack, 1.8f));
                _reveal.InsertCallback(t, () =>
                {
                    if (confetti != null) confetti.Play(true);
                });
            }

            t += 0.35f;
            if (crown != null)
            {
                _reveal.InsertCallback(t, () => crown.anchoredPosition = crownHome + new Vector2(0f, 220f));
                _reveal.Insert(t, crown.DOScale(1f, 0.25f).SetEase(Ease.OutQuad));
                _reveal.Insert(t, crown.DOAnchorPos(crownHome, 0.45f).SetEase(Ease.OutBounce));
            }

            // Hold on the celebration, then the collection (if the level moved any) and the rewards.
            t += 0.45f + celebrationHold;
            _reveal.InsertCallback(t, () => StartCoroutine(AfterCelebration()));
        }

        private IEnumerator AfterCelebration()
        {
            var gains = GameController.Instance != null ? GameController.Instance.LevelMissionGains : null;
            if (collectionPanel != null && collectionPanel.HasProgress(gains))
            {
                var group = collectionPanel.GetComponent<CanvasGroup>();
                if (group == null) group = collectionPanel.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                collectionPanel.gameObject.SetActive(true);
                group.DOFade(1f, 0.25f).SetLink(gameObject);

                yield return collectionPanel.Play(gains, _gameSetting, UI.RewardFly.PillIcon(coinText), AddShownGold);

                yield return group.DOFade(0f, 0.25f).SetLink(gameObject).WaitForCompletion();
                collectionPanel.gameObject.SetActive(false);
            }
            PlayRewards();
        }

        // Collection coins landing in the pill. Only the display: they were saved at the payout.
        private void AddShownGold(int amount)
        {
            if (this == null) return;
            _shownGold += amount;
            coinText.text = $"{_shownGold:N0}";
            Transform pill = coinText.transform.parent;
            pill.DOKill(true);
            pill.DOPunchScale(Vector3.one * 0.15f, 0.15f, 4, 0.5f).SetLink(gameObject);
        }

        // While saving stars for a decor item: how close this win got, and the button says what's next.
        private void SetupGoal()
        {
            bool chaining = StarGoal.KeepPlaying(_gameSetting);
            if (continueLabel != null && chaining) continueLabel.text = "Next Level";
            if (goalLabel == null) return;
            goalLabel.gameObject.SetActive(StarGoal.Active);
            if (!StarGoal.Active) return;
            goalLabel.text = chaining
                ? $"Stars {_gameSetting.totalStars}/{StarGoal.Cost} for {StarGoal.Title}"
                : $"Enough stars for {StarGoal.Title}!";
            goalLabel.transform.localScale = Vector3.zero;
        }

        /// <summary>The gift, the coin and star rows counting up, then the double offer and Continue.</summary>
        private void PlayRewards()
        {
            _reveal?.Kill();
            _reveal = DOTween.Sequence().SetLink(gameObject);

            // With no star to show, the coins take the middle.
            if (rewardRow != null)
            {
                _coinRowHome = rewardRow.anchoredPosition;
                if (starRow == null || _stars <= 0) rewardRow.anchoredPosition = new Vector2(0f, _coinRowHome.y);
            }
            if (starRow != null) starRow.gameObject.SetActive(_stars > 0);

            float t = 0.1f;
            if (gift != null)
            {
                _reveal.Insert(t, gift.DOScale(1f, 0.45f).SetEase(Ease.OutBack, 2.2f));
                _reveal.InsertCallback(t, () => SoundController.Instance.PlayBubbleSoundClips());
            }

            t += 0.4f;
            if (rewardRow != null)
            {
                _reveal.Insert(t, rewardRow.DOScale(1f, 0.3f).SetEase(Ease.OutBack));
                if (rewardLabel != null)
                {
                    int shown = 0;
                    _reveal.Insert(t + 0.1f, DOTween.To(() => shown, x =>
                    {
                        shown = x;
                        rewardLabel.text = x.ToString("N0");
                    }, rewardCoins, 0.6f).SetEase(Ease.OutCubic));
                    _reveal.Insert(t + 0.7f, rewardRow.DOPunchScale(Vector3.one * 0.2f, 0.3f, 6, 0.6f));
                }
            }

            // The star lands after the coins, with a spin and a sparkle of sound.
            if (starRow != null && _stars > 0)
            {
                t += 0.6f;
                if (starLabel != null) starLabel.text = _stars.ToString("N0");
                Transform icon = starRow.Find("Icon");
                _reveal.Insert(t, starRow.DOScale(1f, 0.35f).SetEase(Ease.OutBack, 2f));
                if (icon != null)
                    _reveal.Insert(t, icon.DOLocalRotate(new Vector3(0f, 0f, 360f), 0.5f, RotateMode.FastBeyond360).SetEase(Ease.OutCubic));
                _reveal.InsertCallback(t + 0.2f, () => SoundController.Instance.PlaySuccessClip());
                _reveal.Insert(t + 0.5f, starRow.DOPunchScale(Vector3.one * 0.2f, 0.3f, 6, 0.6f));
            }

            if (goalLabel != null && goalLabel.gameObject.activeSelf)
            {
                _reveal.Insert(t + 0.6f, goalLabel.transform.DOScale(1f, 0.35f).SetEase(Ease.OutBack));
            }

            t += 1.0f;
            if (doubleHolder != null)
            {
                RectTransform rt = (RectTransform)doubleHolder.transform;
                rt.localScale = Vector3.one * 0.4f;
                _reveal.InsertCallback(t, () =>
                {
                    Show(doubleHolder);
                    SoundController.Instance.PlayOpenPopupClip();
                    _offer.Shown();
                });
                _reveal.Insert(t, rt.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 2f));
                _reveal.InsertCallback(t + 0.45f, StartPulse);
            }

            t += continueDelay;
            if (continueHolder != null)
            {
                _reveal.InsertCallback(t, () =>
                {
                    continueHolder.blocksRaycasts = true;
                    continueHolder.interactable = true;
                });
                _reveal.Insert(t, continueHolder.DOFade(1f, 0.4f));
            }
        }

        // A gentle breathing on the offer, so the eye keeps going back to it.
        private void StartPulse()
        {
            if (doubleHolder == null || _claimed) return;
            _pulse = doubleHolder.transform.DOScale(1.06f, 0.55f)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
                .SetLink(gameObject);
        }

        private static void SetScale(Transform target, float scale)
        {
            if (target != null) target.localScale = Vector3.one * scale;
        }

        private static void Hide(CanvasGroup group)
        {
            if (group == null) return;
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
        }

        private static void Show(CanvasGroup group)
        {
            if (group == null) return;
            group.alpha = 1f;
            group.interactable = true;
            group.blocksRaycasts = true;
        }

        // Set once a claim starts paying out, so a second tap can't pay twice or load twice.
        private bool _claimed;

        public void ButtonClaim()
        {
            if (_claimed) return;
            SoundController.Instance.PlayButtonClickClip();
            _offer.Declined(RewardOffer.ChoiceClaimNormal);
            LockClaimButtons();
            StartCoroutine(Pay(rewardCoins));
        }

        public void ButtonDoubleClaim()
        {
            if (_claimed) return;
            SoundController.Instance.PlayButtonClickClip();
            _offer.Accepted();

            // Double bonus is gated behind a rewarded ad. Only pay out x2 once the
            // reward is earned; if the player declines or no ad is ready, stay on the
            // popup so they can still tap Continue.
            void GrantDouble()
            {
                if (_claimed || this == null) return;
                LockClaimButtons();
                StartCoroutine(PayDouble());
            }

            if (RewardedAdController.Instance != null)
            {
                RewardedAdController.Instance.ShowAd(GrantDouble, placement: GameAnalytics.PlacementDoubleReward);
            }
            else
            {
                // No ad controller in this scene: fall back to granting the bonus so
                // the button is never dead.
                GrantDouble();
            }
        }

        // The count doubles in front of the player before going Home, so the reward for
        // watching is something they see happen rather than a number they have to trust.
        private IEnumerator PayDouble()
        {
            int total = rewardCoins * 2;
            if (rewardRow != null && rewardLabel != null)
            {
                _reveal?.Complete();
                int shown = rewardCoins;
                yield return DOTween.To(() => shown, x =>
                    {
                        shown = x;
                        rewardLabel.text = x.ToString("N0");
                    }, total, 0.5f)
                    .SetEase(Ease.OutCubic)
                    .SetLink(gameObject)
                    .WaitForCompletion();
                rewardRow.DOPunchScale(Vector3.one * 0.3f, 0.35f, 6, 0.6f).SetLink(gameObject);
                SoundController.Instance.PlaySuccessClip();
                yield return new WaitForSeconds(0.4f);
            }

            yield return Pay(total);
        }

        // Pays the coins into the save together with the level moving on (one save, so quitting
        // can't lose or repeat it), then goes Home, which flies the coins and the star in.
        private IEnumerator Pay(int coins)
        {
            _reveal?.Complete();
            _gameSetting.totalGold += coins;
            // Added up: levels chained toward a star goal all fly in together once Home is reached.
            HomeScene.PendingCoins += coins;
            HomeScene.PendingStars += _stars;

            foreach (var row in new[] { rewardRow, starRow })
            {
                if (row == null || !row.gameObject.activeSelf) continue;
                row.DOKill(true);
                row.DOScale(0f, 0.25f).SetEase(Ease.InBack).SetLink(gameObject);
            }

            LoadNextLevel(_gameSetting);
            yield break;
        }

        private void LockClaimButtons()
        {
            _claimed = true;
            _pulse?.Kill();
            if (doubleHolder != null) doubleHolder.transform.DOScale(1f, 0.15f).SetLink(gameObject);
            foreach (Transform t in new[] { buttonClaim, buttonDoubleClaim })
            {
                if (t == null) continue;
                var button = t.GetComponent<UnityEngine.UI.Button>();
                if (button != null) button.interactable = false;
            }
            var gate = buttonDoubleClaim != null ? buttonDoubleClaim.GetComponent<AdRewardButton>() : null;
            if (gate != null) gate.Locked = true;
        }

        /// <summary>
        /// Moves the save on one level and goes Home, where the next level is started from - or,
        /// while saving stars for a decor item that is still out of reach, straight into the next
        /// level (lives allowing).
        /// </summary>
        public static void LoadNextLevel(GameSetting gameSetting)
        {
            gameSetting.currentLevel++;
            if (gameSetting.currentLevel >= gameSetting.maximumLevel) gameSetting.currentLevel = gameSetting.maximumLevel - 1;

            gameSetting.currentLevelData = gameSetting.allLevelData[gameSetting.currentLevel];

            RateUsPopup.ArmAfterLevelWin();
            gameSetting.SaveData();

            if (StarGoal.KeepPlaying(gameSetting))
            {
                gameSetting.RefreshLives();
                gameSetting.TryGrantDailyFreeUnlimitedLives();
                if (gameSetting.CanStartLevel)
                {
                    string scene = Settings.GetNextLevelScene(gameSetting.currentLevel, "Game");
                    Transition.LoadLevel(scene, Settings.TransitionTime, Settings.TransitionColor);
                    return;
                }
                // Out of lives: Home, where the out-of-lives gate takes over. The goal stays.
            }
            else if (StarGoal.Active)
            {
                StarGoal.Complete();
            }
            Transition.LoadLevel("Home", Settings.TransitionTime, Settings.TransitionColor);
        }
    }
}
