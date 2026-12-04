using Commons;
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

        private void OnEnable()
        {
            DecorCatalog.Changed += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            DecorCatalog.Changed -= Refresh;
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

            if (progressSlider != null)
            {
                progressSlider.gameObject.SetActive(!allDone);
                progressSlider.maxValue = Mathf.Max(1, total);
                progressSlider.value = owned;
            }
            if (progressText != null) progressText.text = $"{owned}/{total}";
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
