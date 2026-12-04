using System.Collections;
using Commons;
using Controllers;
using DG.Tweening;
using Ricimi;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    public class HomeScene : MonoBehaviour
    {
        public GameSetting _gameSetting;

        [SerializeField] private TextMeshProUGUI coinText;
        [SerializeField] private TextMeshProUGUI starText;
        [SerializeField] private TextMeshProUGUI lifeText;

        [Tooltip("The ∞ glyph over the heart. Shown only while an unlimited-lives window runs.")]
        [SerializeField] private GameObject lifeInfinityIcon;

        [Header("Profile")]
        [SerializeField] private AvatarCatalog avatarCatalog;

        [Tooltip("The top bar's avatar picture.")]
        [SerializeField] private Image avatarImage;

        [Tooltip("Optional — the player's name, if the bar shows one.")]
        [SerializeField] private TextMeshProUGUI playerNameText;

        [Header("Rating prompt")]
        [Tooltip("Rate-Us-Popup. Leave empty to switch the automatic prompt off entirely.")]
        [SerializeField] private GameObject ratePopupPrefab;

        [Tooltip("Seconds to wait after landing on Home before asking, so the prompt does not " +
                 "collide with the scene settling or with anything the win flow left on screen.")]
        [SerializeField] private float ratePromptDelay = 1.5f;

        [Tooltip("Canvas the prompt is parented to. Found by name if left empty - this component " +
                 "lives on SceneContext, which is not itself under a Canvas.")]
        [SerializeField] private Canvas popupCanvas;

        [Header("Level reward fly-in")]
        [Tooltip("Most coin sprites one reward sends flying; a bigger reward splits across them.")]
        [SerializeField] private int maxFlyingCoins = 12;
        [SerializeField] private float rewardStartDelay = 0.35f;
        [SerializeField] private float rewardSpread = 170f;
        [SerializeField] private float rewardFlight = 0.7f;

        /// <summary>
        /// The won level's coins and stars, already added to the save by the win screen and left
        /// here for Home to fly into the pills. Cleared once Home picks them up.
        /// </summary>
        public static int PendingCoins;
        public static int PendingStars;

        /// <summary>True while the level reward is flying in; the story and prompts wait for it.</summary>
        public static bool RewardFlying { get; private set; }

        // Amounts already in the save but not landed in the pills yet, held off the display.
        private int _heldCoins;
        private int _heldStars;

        // The life counter ticks in real time, and gold changes the moment something is bought
        // in the shop tab, so the bar is refreshed on a timer rather than once in Start.
        private const float RefreshIntervalSeconds = 1f;
        private float _nextRefreshAt;

        #region singleton
        public static HomeScene Instance { get; private set; }

        private void Awake()
        {
            // If there is an instance, and it's not me, delete myself.

            if (Instance != null && Instance != this)
            {
                Destroy(this);
            }
            else
            {
                Instance = this;
            }
        }
        #endregion

        public GameSetting GameSetting => _gameSetting;

        private void Start()
        {
            _heldCoins = Mathf.Max(0, PendingCoins);
            _heldStars = Mathf.Max(0, PendingStars);
            PendingCoins = 0;
            PendingStars = 0;
            RewardFlying = _heldCoins > 0 || _heldStars > 0;

            RefreshProfile();
            Refresh();
            if (RewardFlying) StartCoroutine(FlyReward());
            StartCoroutine(MaybeShowRatePrompt());
            InstallJuice();
        }

        // Attached from code so the Home scene file is never re-saved for it.
        private void InstallJuice()
        {
            // The coin pill pops whenever gold changes (a shop purchase, a claimed mission).
            if (coinText != null)
                Juice.UIJuice.PunchOnChange(coinText, coinText.transform.parent, 0.18f);
            // Likewise the star pill, when decor is bought.
            if (starText != null)
                Juice.UIJuice.PunchOnChange(starText, starText.transform.parent, 0.18f);

            Juice.HomeJuice.Install(FindFirstObjectByType<Pagination.PagedRect>());
        }

        /// <summary>
        /// Asks for a rating once the player is idle on Home, having just finished a level.
        /// Everything about *whether* it is due lives in <see cref="GameSetting.CanShowRatePrompt"/>;
        /// this only picks the moment.
        /// </summary>
        private IEnumerator MaybeShowRatePrompt()
        {
            // Read first, so one win can only ever raise one prompt however this exits.
            if (!RateUsPopup.ConsumeArmed()) yield break;
            if (ratePopupPrefab == null || _gameSetting == null) yield break;
            if (!_gameSetting.CanShowRatePrompt) yield break;

            while (RewardFlying) yield return null;
            yield return new WaitForSeconds(ratePromptDelay);

            // Something else got there first - the out-of-lives gate, a purchase, an ad. Asking
            // over the top of it would be the worst possible moment, and the arm is already spent,
            // so this simply waits for the next level instead.
            if (Popup.AnyOpen) yield break;

            Canvas canvas = ResolvePopupCanvas();
            if (canvas == null) yield break;

            // Scheduled the moment it is shown rather than when it is dismissed: every way out of
            // the popup - Later, the X, or backing out of Play's own card - should buy the same
            // week of quiet.
            RateUsPopup.SnoozeAutomaticPrompt();

            GameObject popup = Instantiate(ratePopupPrefab, canvas.rootCanvas.transform, false);
            popup.SetActive(true);
            popup.GetComponent<Popup>().Open();
        }

        /// <summary>
        /// The canvas to hang the prompt on. This component sits on <c>SceneContext</c>, outside
        /// the UI tree, so there is no parent to walk up to. The scene's own canvas is picked by
        /// name and the screen-space overlays other SDKs inject are skipped - landing on one of
        /// those puts the popup on a canvas that is not the game's.
        /// </summary>
        private Canvas ResolvePopupCanvas()
        {
            if (popupCanvas != null) return popupCanvas.rootCanvas;

            Canvas fallback = null;
            foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas) continue;
                if (c.name == "Canvas") return c;
                if (fallback == null && c.renderMode != RenderMode.ScreenSpaceOverlay) fallback = c;
            }
            return fallback;
        }

        /// <summary>
        /// Redraws the name and avatar. Called on load and again by the profile popup after a
        /// save — the profile only changes when the player changes it, so unlike the currencies
        /// it does not belong in the per-second tick.
        /// </summary>
        public void RefreshProfile()
        {
            if (_gameSetting == null) return;

            if (avatarImage != null && avatarCatalog != null)
            {
                avatarImage.sprite = avatarCatalog.Get(_gameSetting.avatarId);
            }

            if (playerNameText != null) playerNameText.text = _gameSetting.playerName;
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextRefreshAt) return;

            _nextRefreshAt = Time.unscaledTime + RefreshIntervalSeconds;
            Refresh();
        }

        /// <summary>
        /// Redraws the top bar. While an unlimited-lives window is running the heart shows ∞
        /// and counts it down; the rest of the time it shows how many lives the player holds.
        /// </summary>
        private void Refresh()
        {
            if (_gameSetting == null) return;

            // Catches a window running out or a life regenerating while the player sits on this
            // screen, so the heart updates there and then instead of at the next boot.
            _gameSetting.RefreshLives();

            if (coinText != null) coinText.text = Mathf.Max(0, _gameSetting.totalGold - _heldCoins).ToString("N0");
            if (starText != null) starText.text = Mathf.Max(0, _gameSetting.totalStars - _heldStars).ToString("N0");

            var remaining = _gameSetting.UnlimitedLivesRemaining;
            bool unlimited = remaining > System.TimeSpan.Zero;

            if (lifeInfinityIcon != null) lifeInfinityIcon.SetActive(unlimited);

            if (lifeText != null)
            {
                lifeText.text = unlimited
                    ? Settings.GetCountdownFormat(remaining)
                    : _gameSetting.totalLife.ToString("N0");
            }
        }
    
        private void OnDestroy()
        {
            if (Instance == this) RewardFlying = false;
        }

        /// <summary>
        /// The level's reward arrives: once the scene transition has cleared, coins and then
        /// stars burst out from the middle of the screen and fly into their pills, each one
        /// ticking its counter up as it lands.
        /// </summary>
        private IEnumerator FlyReward()
        {
            while (FindFirstObjectByType<Transition>() != null) yield return null;
            yield return new WaitForSeconds(rewardStartDelay);

            Canvas canvas = coinText != null ? coinText.canvas.rootCanvas : null;
            Image coinIcon = PillIcon(coinText);
            Image starIcon = PillIcon(starText);

            if (canvas == null)
            {
                _heldCoins = _heldStars = 0;
            }
            else
            {
                // Coins first, the stars half a second behind them.
                float left = _heldCoins > 0 ? Burst(canvas, coinIcon, _heldCoins, maxFlyingCoins, 1f, true) : 0f;
                if (_heldStars > 0)
                {
                    float gap = left > 0f ? 0.5f : 0f;
                    yield return new WaitForSeconds(gap);
                    left = Mathf.Max(left - gap, Burst(canvas, starIcon, _heldStars, 5, 1.5f, false));
                }
                yield return new WaitForSeconds(left + 0.1f);
            }

            _heldCoins = _heldStars = 0;
            Refresh();
            RewardFlying = false;
        }

        // Sends `amount` (split over at most `maxPieces` sprites) from the screen's middle to the
        // pill icon. Returns how long until the last one lands.
        private float Burst(Canvas canvas, Image target, int amount, int maxPieces, float size, bool coins)
        {
            int pieces = Mathf.Clamp(amount, 1, maxPieces);
            int each = amount / pieces;
            int remainder = amount - each * pieces;
            var root = (RectTransform)canvas.transform;
            Vector3 to = target != null ? root.InverseTransformPoint(target.transform.position) : Vector3.zero;
            float iconSize = target != null ? ((RectTransform)target.transform).rect.height : 72f;
            float last = 0f;

            if (SoundController.Instance != null)
            {
                if (coins) SoundController.Instance.PlayBubbleSoundClips();
                else SoundController.Instance.PlayPowerUpClip();
            }

            for (int i = 0; i < pieces; i++)
            {
                int value = each + (i < remainder ? 1 : 0);
                var go = new GameObject(coins ? "Reward Coin" : "Reward Star", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(root, false);
                rt.SetAsLastSibling();
                rt.sizeDelta = Vector2.one * iconSize * size;
                var image = go.GetComponent<Image>();
                image.sprite = target != null ? target.sprite : null;
                image.preserveAspect = true;
                image.raycastTarget = false;

                Vector3 scatter = (Vector3)(Random.insideUnitCircle * rewardSpread * (pieces > 1 ? 1f : 0f));
                rt.localPosition = Vector3.zero;
                rt.localScale = Vector3.zero;

                float delay = i * (coins ? 0.05f : 0.15f);
                float hold = coins ? 0.25f : 0.45f;
                var seq = DOTween.Sequence().SetLink(go);
                seq.AppendInterval(delay);
                seq.Append(rt.DOScale(1f, 0.25f).SetEase(Ease.OutBack));
                seq.Join(rt.DOLocalMove(scatter, 0.3f).SetEase(Ease.OutQuad));
                if (!coins) seq.Join(rt.DOLocalRotate(new Vector3(0f, 0f, 360f), 0.45f, RotateMode.FastBeyond360));
                seq.AppendInterval(hold);
                seq.Append(rt.DOLocalMove(to, rewardFlight).SetEase(Ease.InQuad));
                seq.Join(rt.DOScale(1f / size, rewardFlight).SetEase(Ease.InQuad));
                seq.AppendCallback(() =>
                {
                    if (coins) _heldCoins = Mathf.Max(0, _heldCoins - value);
                    else _heldStars = Mathf.Max(0, _heldStars - value);
                    Refresh();
                    if (!coins && SoundController.Instance != null) SoundController.Instance.PlaySuccessClip();
                    Destroy(go);
                });
                last = Mathf.Max(last, delay + 0.3f + hold + rewardFlight);
            }
            return last;
        }

        private static Image PillIcon(TMP_Text label)
        {
            if (label == null || label.transform.parent == null) return null;
            Transform icon = label.transform.parent.Find("Icon");
            return icon != null ? icon.GetComponent<Image>() : null;
        }
    }
}
