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

        [Header("Area complete")]
        [Tooltip("The chest at the end of the bar. Rattles before the area-complete popup opens.")]
        [SerializeField] private RectTransform chest;
        [Tooltip("Opened once the last piece of an area has landed. Its bonus is already paid.")]
        [SerializeField] private AreaCompletePopup areaCompletePopup;

        // Set while the finished area is being celebrated: the button keeps showing it (full)
        // rather than jumping to the next area under the player's nose.
        private Coroutine _celebrate;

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
            // Cut short by leaving Home: the area stays pending and is celebrated next time.
            if (_celebrate != null) SetTappable(true);
            _celebrate = null;
        }

        public void Refresh()
        {
            if (catalog == null) return;

            if (_celebrate != null) return;
            int finished = DecorCatalog.PendingAreaComplete;
            if (Application.isPlaying && isActiveAndEnabled && finished >= 0 && finished < catalog.areas.Count)
            {
                if (_fill != null) StopCoroutine(_fill);
                _fill = null;
                _celebrate = StartCoroutine(CelebrateArea(finished));
                return;
            }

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

        /// <summary>
        /// The finished area's last beat: wait for the shop to close and the decor to land, run
        /// the bar up to full, rattle the chest, then open the area-complete popup. Only once that
        /// closes does the button move on to the next area (or "coming soon").
        /// </summary>
        private IEnumerator CelebrateArea(int areaIndex)
        {
            DecorCatalog.DecorArea area = catalog.areas[areaIndex];
            int total = area.items.Count;

            // Not tappable meanwhile: the shop would already be showing the next area.
            SetTappable(false);

            // Show the finished area as it stood before its last piece, whatever was drawn before.
            int from = _shownArea == areaIndex && _shownOwned >= 0 ? Mathf.Min(_shownOwned, total) : Mathf.Max(0, total - 1);
            if (areaText != null) areaText.text = string.Format(areaFormat, areaIndex + 1);
            if (comingSoon != null) comingSoon.SetActive(false);
            if (hideWhenComingSoon != null) foreach (var go in hideWhenComingSoon) if (go != null) go.SetActive(true);
            if (completedLabel != null) completedLabel.SetActive(false);
            SwingSign(false);
            if (progressSlider != null)
            {
                progressSlider.gameObject.SetActive(true);
                progressSlider.maxValue = Mathf.Max(1, total);
                progressSlider.DOKill();
                progressSlider.value = from;
            }
            if (progressText != null) progressText.text = $"{from}/{total}";

            var display = FindFirstObjectByType<HomeDecorDisplay>();
            yield return new WaitForSeconds(0.2f);
            while (DecorPopup.IsOpen || Popup.AnyOpen || (display != null && display.IsRevealing)) yield return null;
            yield return new WaitForSeconds(0.25f);

            // The bar fills all the way.
            if (progressSlider != null)
            {
                if (SoundController.Instance != null) SoundController.Instance.PlayBarFill();
                yield return progressSlider.DOValue(total, 0.8f).SetEase(Ease.OutCubic)
                    .SetLink(progressSlider.gameObject).WaitForCompletion();
            }
            if (progressText != null)
            {
                progressText.text = $"{total}/{total}";
                progressText.transform.DOKill(true);
                progressText.transform.DOPunchScale(Vector3.one * 0.3f, 0.35f, 6, 0.5f).SetLink(progressText.gameObject);
            }
            transform.DOKill(true);
            transform.DOPunchScale(Vector3.one * 0.06f, 0.35f, 6, 0.5f).SetLink(gameObject);

            // The chest rattles, wanting to be opened.
            if (chest != null)
            {
                yield return new WaitForSeconds(0.2f);
                if (SoundController.Instance != null) SoundController.Instance.PlayWhooshSoundClips();
                chest.DOKill(true);
                yield return DOTween.Sequence().SetLink(chest.gameObject)
                    .Append(chest.DOScale(1.35f, 0.25f).SetEase(Ease.OutBack))
                    .Join(chest.DOShakeRotation(0.6f, new Vector3(0f, 0f, 20f), 20, 0f, true))
                    .Append(chest.DOScale(1f, 0.2f).SetEase(Ease.InQuad))
                    .WaitForCompletion();
                chest.localRotation = Quaternion.identity;
            }
            else
            {
                yield return new WaitForSeconds(0.4f);
            }

            // Shown once: cleared as it opens, so a second Home visit can't replay it.
            DecorCatalog.PendingAreaComplete = -1;

            Popup opened = OpenAreaCompletePopup(areaIndex);
            if (opened != null)
            {
                bool closed = false;
                opened.onClose += () => closed = true;
                while (!closed && opened != null) yield return null;
            }

            _celebrate = null;
            SetTappable(true);
            // Moving on: snap to the next area (or coming soon), with a pop to mark the change.
            _shownOwned = -1;
            _shownArea = -1;
            Refresh();
            transform.DOKill(true);
            transform.DOPunchScale(Vector3.one * 0.1f, 0.4f, 6, 0.5f).SetLink(gameObject);
        }

        private void SetTappable(bool on)
        {
            // Raycasts, not interactable: the kit's Disabled animation would fade the button to
            // half right in the middle of its celebration.
            var group = GetComponent<CanvasGroup>();
            if (group != null) group.blocksRaycasts = on;
        }

        private Popup OpenAreaCompletePopup(int areaIndex)
        {
            if (areaCompletePopup == null) return null;
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return null;

            AreaCompletePopup instance = Instantiate(areaCompletePopup, canvas.transform, false);
            instance.gameObject.SetActive(true);
            // Named the way this button names it ("Area 1"), not by the catalog's title.
            instance.Setup(string.Format(areaFormat, areaIndex + 1), DecorCatalog.AreaCompletePowerupBonus);
            var popup = instance.GetComponent<Popup>();
            if (popup != null) popup.Open();
            return popup;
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
