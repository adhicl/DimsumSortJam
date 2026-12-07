using System.Collections;
using System.Collections.Generic;
using Commons;
using Controllers;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// The collection step of the win screen, shown in its middle under the "Level Complete"
    /// ribbon: one row per jajanan the level collected, each bar filling from where it stood
    /// before the level to where it is now. A bar that fills up pays out by itself - its coins
    /// go into the save at once and fly into the coin pill - and runs back down for its next
    /// goal. Nothing to press: <see cref="Play"/> finishes a moment after the last bar is done.
    ///
    /// The progress itself was saved when the level was won (<c>GameController.CommitMissionProgress</c>).
    /// Rows come from the same <see cref="MissionCatalog"/> as the Missions tab on Home.
    /// </summary>
    public class CollectionProgressPanel : MonoBehaviour
    {
        [SerializeField] private MissionCatalog catalog;
        [SerializeField] private MissionItemView rowPrefab;

        [Tooltip("Where the rows go. Has a VerticalLayoutGroup and a ContentSizeFitter.")]
        [SerializeField] private RectTransform listContent;
        [Tooltip("Scrolls to keep the row being filled in view when the rows don't all fit.")]
        [SerializeField] private ScrollRect scrollRect;

        [Header("Timing")]
        [SerializeField] private float rowStagger = 0.35f;
        [SerializeField] private float fillDuration = 0.9f;
        [Tooltip("Seconds to wait after the last bar (and its coins) before moving on.")]
        [SerializeField] private float endHold = 1.0f;

        private readonly List<MissionItemView> _rows = new List<MissionItemView>();

        /// <summary>True when the level moved at least one mission, i.e. there is something to show.</summary>
        public bool HasProgress(IReadOnlyDictionary<string, int> gains)
        {
            if (catalog == null || gains == null || gains.Count == 0) return false;
            foreach (var entry in catalog.missions)
            {
                if (MissionCatalog.CountIn(entry, gains) > 0) return true;
            }
            return false;
        }

        /// <summary>
        /// Builds the rows and plays them through; done once every bar has filled, paid out and
        /// its coins have landed, plus a short hold. Landed coins are reported to
        /// <paramref name="onCoinsLanded"/> so the coin pill can count up.
        /// </summary>
        public IEnumerator Play(IReadOnlyDictionary<string, int> gains, GameSetting setting,
            Image coinIcon, System.Action<int> onCoinsLanded)
        {
            gameObject.SetActive(true);
            if (catalog == null || rowPrefab == null || listContent == null || setting == null) yield break;

            for (int i = listContent.childCount - 1; i >= 0; i--) Destroy(listContent.GetChild(i).gameObject);
            _rows.Clear();

            var layer = (RectTransform)GetComponentInParent<Canvas>().rootCanvas.transform;
            float busyUntil = 0f;
            float start = Time.time;
            float delay = 0.1f;

            foreach (var entry in catalog.missions)
            {
                int gained = MissionCatalog.CountIn(entry, gains);
                if (gained <= 0) continue;

                int now = MissionCatalog.CurrentCount(entry, setting);
                int before = Mathf.Max(0, now - gained);
                int target = MissionCatalog.TargetFor(entry, setting);

                var view = Instantiate(rowPrefab, listContent);
                _rows.Add(view);
                view.Bind(entry.icon, entry.variantIcons, entry.title, before, target,
                    MissionCatalog.RewardFor(entry, setting), null);
                view.LockClaim();

                // Pop the row in, run its bar up, and if it filled, pay out on the spot.
                var rt = (RectTransform)view.transform;
                rt.localScale = Vector3.zero;
                var captured = entry;
                var seq = DOTween.Sequence().SetLink(view.gameObject);
                seq.AppendInterval(delay);
                seq.AppendCallback(() => ScrollTo(rt));
                seq.Append(rt.DOScale(1f, 0.3f).SetEase(Ease.OutBack));
                seq.AppendCallback(() => view.ShowCount(before, target));
                seq.AppendCallback(view.LockClaim);
                // The gain sound once as the bar starts up; the old per-step ticks only when it is unassigned.
                seq.AppendCallback(() =>
                {
                    var sound = SoundController.Instance;
                    if (sound != null && sound.HasCollectionGain) sound.PlayCollectionGain();
                });
                seq.Append(view.AnimateCount(before, now, target, fillDuration, step =>
                {
                    var sound = SoundController.Instance;
                    if (sound != null && !sound.HasCollectionGain) sound.PlayFillTick((float)step / target);
                }));
                float rowDone = delay + 0.3f + fillDuration;

                if (now >= target)
                {
                    seq.AppendCallback(() =>
                    {
                        rt.DOPunchScale(Vector3.one * 0.08f, 0.35f, 6, 0.6f).SetLink(view.gameObject);
                        if (SoundController.Instance != null) SoundController.Instance.PlaySuccessClip();
                        PayOut(captured, view, setting, layer, coinIcon, onCoinsLanded);
                    });
                    // Coins in flight plus the bar running back down.
                    rowDone += 1.6f;
                }

                busyUntil = Mathf.Max(busyUntil, rowDone);
                delay += rowStagger;
            }

            if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;

            while (Time.time - start < busyUntil + endHold) yield return null;
        }

        // The bar was full: pay its coins into the save now, fly them to the pill, and run the
        // bar back down to its next goal.
        private static void PayOut(MissionsListController.MissionEntry entry, MissionItemView view, GameSetting setting,
            RectTransform layer, Image coinIcon, System.Action<int> onCoinsLanded)
        {
            int reward = MissionCatalog.RewardFor(entry, setting);
            int target = MissionCatalog.TargetFor(entry, setting);
            if (!MissionCatalog.TryClaim(entry, setting)) return;
            MissionsListController.RaiseProgressChanged();

            Transform from = view.RewardButton != null ? view.RewardButton : view.transform;
            if (SoundController.Instance != null) SoundController.Instance.PlayBubbleSoundClips();
            var coins = RewardFly.Options.Coins;
            coins.spread = 90f;
            coins.hold = 0.1f;
            RewardFly.Burst(layer, coinIcon, from.position, reward, coins, value => onCoinsLanded?.Invoke(value));

            int nextTarget = MissionCatalog.TargetFor(entry, setting);
            int nextReward = MissionCatalog.RewardFor(entry, setting);
            view.AnimateCount(target, 0, target, 0.5f).SetDelay(0.3f).SetLink(view.gameObject)
                .OnComplete(() =>
                {
                    view.ShowCount(0, nextTarget);
                    view.SetReward(nextReward);
                    view.LockClaim();
                });
        }

        // Keeps the row about to fill inside the viewport when the list is taller than it.
        private void ScrollTo(RectTransform row)
        {
            if (scrollRect == null || scrollRect.viewport == null) return;
            Canvas.ForceUpdateCanvases();
            float viewH = scrollRect.viewport.rect.height;
            float contentH = listContent.rect.height;
            if (contentH <= viewH) return;

            float rowBottom = -row.anchoredPosition.y + row.rect.height * (1f - row.pivot.y) + 24f;
            float wanted = Mathf.Clamp(rowBottom - viewH, 0f, contentH - viewH);
            if (wanted <= listContent.anchoredPosition.y) return;
            scrollRect.StopMovement();
            listContent.DOKill();
            listContent.DOAnchorPosY(wanted, 0.3f).SetEase(Ease.OutQuad).SetLink(gameObject);
        }
    }
}
