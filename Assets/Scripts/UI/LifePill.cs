using Commons;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// The heart pill in a popup's top bar (pause, win, out of moves...). Shows the same as the
    /// one on Home: how many lives the player holds, or ∞ and the time left while unlimited
    /// lives run. Display only - its button and popup opener are switched off, since there is
    /// nothing to do with lives in the middle of a level.
    /// </summary>
    public class LifePill : MonoBehaviour
    {
        [SerializeField] private GameSetting gameSetting;
        [SerializeField] private TextMeshProUGUI label;
        [Tooltip("Shown while unlimited lives run.")]
        [SerializeField] private GameObject infinityIcon;
        [Tooltip("Leave off: the pill is display-only. On keeps whatever its button was wired to.")]
        [SerializeField] private bool clickable;

        private float _nextRefresh;

        private void Reset()
        {
            var value = transform.Find("Label-Value");
            if (value != null) label = value.GetComponent<TextMeshProUGUI>();
            var infinity = transform.Find("Icon/Infinity");
            if (infinity != null) infinityIcon = infinity.gameObject;
        }

        private void Awake()
        {
            if (clickable) return;
            var button = GetComponent<Button>();
            if (button != null) button.enabled = false;
            // The popup opener listens to the button; switch it off too so nothing can call it.
            foreach (var behaviour in GetComponents<MonoBehaviour>())
            {
                if (behaviour != null && behaviour.GetType().Name == "PopupOpener") behaviour.enabled = false;
            }
        }

        private void OnEnable()
        {
            Refresh();
        }

        // Unscaled: the pause popup stops time, and the countdown should still tick.
        private void Update()
        {
            if (Time.unscaledTime < _nextRefresh) return;
            Refresh();
        }

        private void Refresh()
        {
            _nextRefresh = Time.unscaledTime + 0.5f;
            if (gameSetting == null) return;
            gameSetting.RefreshLives();
            string text = Format(gameSetting, out bool unlimited);
            if (label != null) label.text = text;
            if (infinityIcon != null) infinityIcon.SetActive(unlimited);
        }

        /// <summary>The heart pill's text, shared with Home's top bar so the two always agree.</summary>
        public static string Format(GameSetting setting, out bool unlimited)
        {
            var remaining = setting.UnlimitedLivesRemaining;
            unlimited = remaining > System.TimeSpan.Zero;
            return unlimited ? Settings.GetCountdownFormat(remaining) : setting.totalLife.ToString("N0");
        }
    }
}
