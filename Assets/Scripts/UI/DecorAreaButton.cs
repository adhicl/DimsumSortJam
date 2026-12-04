using System.Collections;
using Commons;
using Controllers;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// The decor button on Home: the current area's number, a bar of how much of it is bought
    /// and the chest waiting at the end. Tapping it opens <see cref="DecorPopup"/> (through the
    /// PopupOpener on the same object, wired to the button's onClick). Once every built area is
    /// decorated it announces the next area as coming soon.
    /// </summary>
    public class DecorAreaButton : MonoBehaviour
    {
        [SerializeField] private GameSetting gameSetting;
        [SerializeField] private DecorCatalog catalog;

        [SerializeField] private TextMeshProUGUI areaText;
        [Tooltip("{0} is the area's number, counting from 1.")]
        [SerializeField] private string areaFormat = "Area {0}";

        [SerializeField] private Slider progressSlider;
        [SerializeField] private TextMeshProUGUI progressText;

        [Tooltip("Shown instead of the bar once every area is fully decorated.")]
        [SerializeField] private GameObject completedLabel;

        [Header("Coming soon")]
        [Tooltip("Shown once every built area is done: the next area is announced but not out yet.")]
        [SerializeField] private GameObject comingSoon;
        [Tooltip("Hidden while coming soon shows (the bar, the chest).")]
        [SerializeField] private GameObject[] hideWhenComingSoon;
        [Tooltip("Optional: swings gently while coming soon shows.")]
        [SerializeField] private Transform comingSoonSign;

        // The count the bar is showing. A purchase moves it only after the shop has closed and
        // the decor has landed, so the bar filling is the last beat of buying something.
        private int _shownOwned = -1;
        private int _shownArea = -1;
        private Coroutine _fill;

        private void OnEnable()
        {
            DecorCatalog.Changed += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            DecorCatalog.Changed -= Refresh;
            _fill = null;
        }

        public void Refresh()
        {
            if (catalog == null) return;

            int index = catalog.CurrentAreaIndex(gameSetting);
            DecorCatalog.DecorArea area = index >= 0 ? catalog.areas[index] : null;
            int total = area != null ? area.items.Count : 0;
            int owned = DecorCatalog.OwnedCount(area, gameSetting);
            bool allDone = area != null && owned >= total && index == catalog.areas.Count - 1;

            // With a coming-soon panel, a finished last area announces the next one instead.
            bool announceNext = allDone && comingSoon != null;
            int shownArea = announceNext ? index + 2 : index + 1;
            if (areaText != null) areaText.text = string.Format(areaFormat, shownArea);

            bool grew = Application.isPlaying && isActiveAndEnabled && index == _shownArea
                        && _shownOwned >= 0 && owned > _shownOwned && !allDone;
            if (progressSlider != null)
            {
                progressSlider.gameObject.SetActive(!allDone);
                progressSlider.maxValue = Mathf.Max(1, total);
                if (!grew && _fill == null) progressSlider.value = owned;
            }
            if (grew)
            {
                if (_fill == null) _fill = StartCoroutine(FillLater(total));
            }
            else if (_fill == null)
            {
                _shownOwned = owned;
                if (progressText != null) progressText.text = $"{owned}/{total}";
            }
            _shownArea = index;
            if (completedLabel != null) completedLabel.SetActive(allDone && !announceNext);

            if (comingSoon != null) comingSoon.SetActive(announceNext);
            if (hideWhenComingSoon != null)
            {
                foreach (var go in hideWhenComingSoon)
                {
                    if (go != null) go.SetActive(!announceNext);
                }
            }
            SwingSign(announceNext);
        }

        // Waits for the shop to close and the diorama to finish its reveal, then runs the bar up
        // with a sweep sound and a pop.
        private IEnumerator FillLater(int total)
        {
            var display = FindFirstObjectByType<HomeDecorDisplay>();
            yield return new WaitForSeconds(0.2f);
            while (DecorPopup.IsOpen || (display != null && display.IsRevealing)) yield return null;
            yield return new WaitForSeconds(0.25f);

            int owned = DecorCatalog.OwnedCount(catalog.CurrentArea(gameSetting), gameSetting);
            if (progressSlider != null)
            {
                if (SoundController.Instance != null) SoundController.Instance.PlayBarFill();
                progressSlider.DOKill();
                yield return progressSlider.DOValue(owned, 0.8f).SetEase(Ease.OutCubic)
                    .SetLink(progressSlider.gameObject).WaitForCompletion();
            }
            _shownOwned = owned;
            if (progressText != null)
            {
                progressText.text = $"{owned}/{total}";
                progressText.transform.DOKill(true);
                progressText.transform.DOPunchScale(Vector3.one * 0.3f, 0.35f, 6, 0.5f).SetLink(progressText.gameObject);
            }
            transform.DOKill(true);
            transform.DOPunchScale(Vector3.one * 0.06f, 0.35f, 6, 0.5f).SetLink(gameObject);
            _fill = null;
            // Something else may have been bought meanwhile, or the area finished.
            Refresh();
        }

        private void SwingSign(bool on)
        {
            if (comingSoonSign == null) return;
            comingSoonSign.DOKill();
            comingSoonSign.localRotation = Quaternion.Euler(0f, 0f, on ? -6f : 0f);
            if (!on || !Application.isPlaying) return;
            comingSoonSign.DOLocalRotate(new Vector3(0f, 0f, 6f), 1.1f)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(comingSoonSign.gameObject);
        }
    }
}
