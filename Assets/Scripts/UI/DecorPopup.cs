using System.Collections.Generic;
using Commons;
using Controllers;
using DG.Tweening;
using Ricimi;
using TMPro;
using UI.Juice;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// The decor shop for the current area, opened from <see cref="DecorAreaButton"/>. Shows the
    /// area's progress toward its chest, a divider, then the next few goals - only
    /// <see cref="visibleGoals"/> at a time, in catalog order.
    ///
    /// Plays its own entrance (the card, the divider and each goal pop in one after another), so
    /// the generic popup reveal leaves it alone. Goals are paid in stars, earned by winning
    /// levels; a tap on one the player cannot afford yet shakes the button and offers to play
    /// the next level for more (<see cref="NotEnoughStarsPopup"/>). Buying
    /// one flies the stars into it and closes the popup, so the decor can arrive in the diorama.
    /// </summary>
    public class DecorPopup : MonoBehaviour, IOwnsRevealAnimation
    {
        [SerializeField] private GameSetting gameSetting;
        [SerializeField] private DecorCatalog catalog;

        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private Slider progressSlider;
        [SerializeField] private TextMeshProUGUI progressText;

        [Tooltip("How many unbought goals are listed at once.")]
        [SerializeField] private int visibleGoals = 2;

        [Tooltip("An inactive row inside the list, copied once per goal.")]
        [SerializeField] private DecorItemRow rowTemplate;
        [SerializeField] private Transform rowParent;

        [Tooltip("Shown in place of the goals once the area is fully decorated.")]
        [SerializeField] private GameObject completedLabel;

        [Tooltip("Optional: decor the story hasn't reached yet stays out of the shop.")]
        [SerializeField] private StoryBook story;
        [Tooltip("Shown in place of the goals while everything left is still locked by the story.")]
        [SerializeField] private GameObject lockedLabel;

        [Tooltip("Pieces above the goals that pop in first when the popup opens (progress card, divider).")]
        [SerializeField] private Transform[] revealFirst;

        [SerializeField] private float revealDelay = 0.2f;
        [SerializeField] private float revealStagger = 0.1f;

        [Tooltip("Shown when the player taps a goal they can't afford yet.")]
        [SerializeField] private NotEnoughStarsPopup notEnoughStarsPopup;

        [Header("Spending")]
        [Tooltip("Most star sprites one purchase sends flying; a bigger price splits across them.")]
        [SerializeField] private int maxFlyingStars = 8;
        [SerializeField] private float starSize = 64f;
        [SerializeField] private float starBurstRadius = 60f;
        [SerializeField] private float starStagger = 0.07f;
        [SerializeField] private float starFlight = 0.45f;
        [Tooltip("Pause after the last star lands before the popup closes and the decor arrives.")]
        [SerializeField] private float closeDelay = 0.6f;

        // Rows on screen, by item id, so a purchase only touches the row bought and the one added.
        private readonly Dictionary<string, DecorItemRow> _rows = new Dictionary<string, DecorItemRow>();
        private bool _busy;

        private static int _openCount;

        /// <summary>
        /// Set by Home before opening the shop for a reached <see cref="StarGoal"/>: that item's
        /// buy button pulses so the player knows where to tap.
        /// </summary>
        public static string HighlightNext;

        /// <summary>True while a decor popup is on screen.</summary>
        public static bool IsOpen => _openCount > 0;

        /// <summary>
        /// Raised when a decor popup goes away, so the diorama can show what was bought once the
        /// player can actually see it (<see cref="HomeDecorDisplay"/>).
        /// </summary>
        public static event System.Action Closed;

        // Statics survive play sessions when domain reload is off; start each one clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _openCount = 0;
            Closed = null;
            HighlightNext = null;
        }

        private void OnDisable()
        {
            _openCount = Mathf.Max(0, _openCount - 1);
            Closed?.Invoke();
        }

        private void OnEnable()
        {
            _openCount++;
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            Refresh(false);
            NotifyAreaViewed();
            SyncRows(out var added);

            var reveal = new List<Transform>();
            if (revealFirst != null) foreach (var t in revealFirst) if (t != null) reveal.Add(t);
            reveal.AddRange(added);
            if (completedLabel != null && completedLabel.activeSelf) reveal.Add(completedLabel.transform);
            if (lockedLabel != null && lockedLabel.activeSelf) reveal.Add(lockedLabel.transform);
            UIJuice.PopIn(reveal, revealDelay, revealStagger);
            HighlightGoal(revealDelay + revealStagger * reveal.Count + 0.3f);
        }

        // The goal the player saved stars for: its buy button breathes until tapped.
        private void HighlightGoal(float delay)
        {
            string id = HighlightNext;
            HighlightNext = null;
            if (string.IsNullOrEmpty(id) || !_rows.TryGetValue(id, out var row) || row == null || row.BuyButton == null) return;
            Transform button = row.BuyButton;
            DOTween.Sequence().SetLink(button.gameObject).SetUpdate(true)
                .AppendInterval(delay)
                .Append(button.DOPunchScale(Vector3.one * 0.25f, 0.4f, 6, 0.5f))
                .Append(button.DOScale(1.1f, 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));
        }

        private DecorCatalog.DecorArea Area => catalog != null ? catalog.CurrentArea(gameSetting) : null;

        private bool IsOwned(DecorCatalog.DecorItem item)
        {
            return gameSetting != null && gameSetting.HasDecor(item.id);
        }

        // Unbought and not held back by the story.
        private bool IsOffered(DecorCatalog.DecorItem item)
        {
            return !IsOwned(item) && (story == null || story.IsDecorUnlocked(item.id, gameSetting));
        }

        /// <summary>Title, progress bar and the completed label.</summary>
        private void Refresh(bool animate)
        {
            DecorCatalog.DecorArea area = Area;
            if (area == null) return;

            int owned = DecorCatalog.OwnedCount(area, gameSetting);
            int total = area.items.Count;

            if (titleText != null) titleText.text = area.title;
            if (progressSlider != null)
            {
                progressSlider.maxValue = Mathf.Max(1, total);
                progressSlider.DOKill();
                if (animate)
                {
                    progressSlider.DOValue(owned, 0.6f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(progressSlider.gameObject);
                    if (SoundController.Instance != null && owned > progressSlider.value) SoundController.Instance.PlayBarFill();
                }
                else progressSlider.value = owned;
            }
            if (progressText != null)
            {
                progressText.text = $"{owned}/{total}";
                if (animate) ScaleJuice.For(progressText).Punch(0.25f, 0.35f);
            }
            if (completedLabel != null) completedLabel.SetActive(owned >= total);
            if (lockedLabel != null) lockedLabel.SetActive(owned < total && !area.items.Exists(IsOffered));
        }

        /// <summary>
        /// Makes the rows match the next <see cref="visibleGoals"/> unbought items: removes rows
        /// no longer due, creates rows for newly due ones (returned, to be popped in) and binds
        /// them all with today's prices and balance.
        /// </summary>
        private void SyncRows(out List<Transform> added)
        {
            added = new List<Transform>();
            DecorCatalog.DecorArea area = Area;
            if (area == null || rowTemplate == null || rowParent == null) return;

            var due = new List<DecorCatalog.DecorItem>();
            foreach (var item in area.items)
            {
                if (due.Count >= visibleGoals) break;
                if (IsOffered(item)) due.Add(item);
            }

            var dueIds = new HashSet<string>();
            foreach (var item in due) dueIds.Add(item.id);
            var stale = new List<string>();
            foreach (var pair in _rows) if (!dueIds.Contains(pair.Key)) stale.Add(pair.Key);
            foreach (var id in stale)
            {
                if (_rows[id] != null) Destroy(_rows[id].gameObject);
                _rows.Remove(id);
            }

            foreach (var item in due)
            {
                bool isNewRow = !_rows.TryGetValue(item.id, out var row) || row == null;
                if (isNewRow)
                {
                    row = Instantiate(rowTemplate, rowParent);
                    row.gameObject.SetActive(true);
                    _rows[item.id] = row;
                    added.Add(row.transform);
                }
                // Keeps catalog order even when a row in the middle was the one bought.
                row.transform.SetAsLastSibling();

                bool canAfford = DecorCatalog.CanAfford(item, gameSetting);
                var captured = item;
                row.Bind(item, false, canAfford, () => OnBuyClicked(captured));

                // Only on the row's first-ever appearance - NotifyUpgradeAvailable dedupes per
                // item id itself, but checking here too avoids a pointless call every refresh.
                if (isNewRow) NotifyUpgradeAvailable(area, item);
            }
            if (completedLabel != null) completedLabel.transform.SetAsLastSibling();
            if (lockedLabel != null) lockedLabel.transform.SetAsLastSibling();
        }

        private void OnBuyClicked(DecorCatalog.DecorItem item)
        {
            if (_busy) return;
            if (SoundController.Instance != null) SoundController.Instance.PlayButtonClickClip();

            if (catalog != null && catalog.TryBuy(item, gameSetting))
            {
                PlayBought(item);
                return;
            }

            // Not enough stars yet: shake the button, then offer the next level to earn more.
            if (_rows.TryGetValue(item.id, out var row) && row != null && row.BuyButton != null)
            {
                row.BuyButton.DOKill(true);
                row.BuyButton.DOShakeAnchorPos(0.35f, new Vector2(14f, 0f), 18, 0f).SetUpdate(true)
                    .SetLink(row.gameObject);
            }
            NotifyUpgradeFailed(item);
            ShowNotEnoughStars(item);
        }

        // ---------------------------------------------------------------- analytics

        private void NotifyAreaViewed()
        {
            DecorCatalog.DecorArea area = Area;
            if (catalog == null || area == null) return;
            int areaIndex = catalog.CurrentAreaIndex(gameSetting);
            GameAnalytics.DecorationAreaViewed(DecorCatalog.AreaId(areaIndex), DecorCatalog.AreaProgressPercent(area, gameSetting));
        }

        private void NotifyUpgradeAvailable(DecorCatalog.DecorArea area, DecorCatalog.DecorItem item)
        {
            if (catalog == null) return;
            int areaIndex = catalog.AreaIndexOf(item);
            if (areaIndex < 0) return;
            int progress = DecorCatalog.AreaProgressPercent(area, gameSetting);
            GameAnalytics.DecorationUpgradeAvailable(DecorCatalog.AreaId(areaIndex), item.id,
                DecorCatalog.UpgradeLevelOf(area, item), item.cost, progress);
        }

        // Only reached when the buy failed for lack of stars: a buy button only shows for an
        // unowned, currently offered item, so TryBuy's other failure cases never surface here.
        private void NotifyUpgradeFailed(DecorCatalog.DecorItem item)
        {
            if (catalog == null) return;
            int areaIndex = catalog.AreaIndexOf(item);
            if (areaIndex < 0) return;
            DecorCatalog.DecorArea area = catalog.areas[areaIndex];
            int progress = DecorCatalog.AreaProgressPercent(area, gameSetting);
            GameAnalytics.DecorationUpgradeFailed(DecorCatalog.AreaId(areaIndex), item.id,
                DecorCatalog.UpgradeLevelOf(area, item), item.cost, progress);
        }

        private void ShowNotEnoughStars(DecorCatalog.DecorItem item)
        {
            if (notEnoughStarsPopup == null) return;

            int have = gameSetting != null ? gameSetting.totalStars : 0;
            var popup = Instantiate(notEnoughStarsPopup, transform.parent, false);
            popup.gameObject.SetActive(true);
            // Playing from here saves stars toward this item: levels chain until it's affordable.
            popup.Setup(Mathf.Max(1, item.cost - have), item.title, () =>
            {
                StarGoal.Set(item);
                PlayNextLevel();
            });
            var opener = popup.GetComponent<Popup>();
            if (opener != null) opener.Open();
        }

        // Leaves for the next level the same way Home's Play button does, lives check included.
        private void PlayNextLevel()
        {
            var popup = GetComponent<Popup>();
            if (popup != null) popup.Close();

            var play = FindFirstObjectByType<PlayButton>();
            if (play != null)
            {
                play.StartLevel();
                return;
            }
            string scene = Settings.GetNextLevelScene(gameSetting.currentLevel, "Game");
            Transition.LoadLevel(scene, Settings.TransitionTime, Settings.TransitionColor);
        }

        /// <summary>
        /// The stars are spent in front of the player: they burst out of the price and fly into
        /// the item's picture while the price counts down, the area bar fills, and then the popup
        /// closes so <see cref="HomeDecorDisplay"/> can show the decor arriving in the diorama.
        /// The purchase itself was already charged and saved by TryBuy; this is only the show.
        /// </summary>
        private void PlayBought(DecorCatalog.DecorItem item)
        {
            _busy = true;
            foreach (var pair in _rows) if (pair.Value != null) pair.Value.LockBuy();

            if (!_rows.TryGetValue(item.id, out var row) || row == null || row.Icon == null)
            {
                Refresh(true);
                CloseSoon(0.5f);
                return;
            }

            Image source = row.CostIcon;
            Sprite sprite = source != null ? source.sprite : null;
            Vector3 from = source != null ? source.transform.position : row.BuyButton.position;
            RectTransform target = row.Icon;

            int pieces = Mathf.Clamp(item.cost, 1, maxFlyingStars);
            int shownCost = item.cost;
            int landed = 0;

            if (source != null) source.transform.DOPunchScale(Vector3.one * 0.3f, 0.2f, 6, 0.5f).SetUpdate(true).SetLink(source.gameObject);

            for (int i = 0; i < pieces; i++)
            {
                // Each piece stands for a share of the price, so the count reaches 0 on the last one.
                int value = item.cost / pieces + (i < item.cost % pieces ? 1 : 0);
                RectTransform star = SpawnStar(sprite, from);
                Vector3 burst = from + (Vector3)(Random.insideUnitCircle * starBurstRadius * star.lossyScale.x)
                                     + Vector3.up * starBurstRadius * 0.5f * star.lossyScale.x;

                DOTween.Sequence().SetUpdate(true).SetLink(star.gameObject)
                    .Append(star.DOMove(burst, 0.18f).SetEase(Ease.OutQuad))
                    .Join(star.DOScale(1f, 0.18f).SetEase(Ease.OutBack))
                    .AppendInterval(0.05f + i * starStagger)
                    .Append(star.DOMove(target.position, starFlight).SetEase(Ease.InBack, 1.2f))
                    .Join(star.DOScale(0.55f, starFlight).SetEase(Ease.InQuad))
                    .Join(star.DORotate(new Vector3(0f, 0f, Random.Range(-180f, 180f)), starFlight, RotateMode.FastBeyond360))
                    .AppendCallback(() =>
                    {
                        Destroy(star.gameObject);
                        shownCost -= value;
                        row.ShowCost(Mathf.Max(0, shownCost));
                        target.DOKill(true);
                        target.DOPunchScale(Vector3.one * 0.18f, 0.18f, 5, 0.5f).SetUpdate(true).SetLink(target.gameObject);
                        if (SoundController.Instance != null) SoundController.Instance.PlayBubbleSoundClips();

                        if (++landed < pieces) return;
                        // All spent: the bar fills, the row celebrates, then away we go.
                        Refresh(true);
                        row.transform.DOKill(true);
                        row.transform.DOPunchScale(Vector3.one * 0.08f, 0.3f, 6, 0.5f).SetUpdate(true).SetLink(row.gameObject);
                        if (SoundController.Instance != null) SoundController.Instance.PlaySuccessClip();
                        CloseSoon(closeDelay);
                    });
            }
        }

        private RectTransform SpawnStar(Sprite sprite, Vector3 position)
        {
            var go = new GameObject("Flying-Star", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(transform, false);
            rt.SetAsLastSibling();
            rt.sizeDelta = new Vector2(starSize, starSize);
            rt.position = position;
            rt.localScale = Vector3.one * 0.4f;
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return rt;
        }

        private void CloseSoon(float delay)
        {
            DOVirtual.DelayedCall(delay, () =>
            {
                if (this == null) return;
                var popup = GetComponent<Popup>();
                if (popup != null) popup.Close();
                else gameObject.SetActive(false);
            }).SetUpdate(true).SetLink(gameObject);
        }
    }
}
