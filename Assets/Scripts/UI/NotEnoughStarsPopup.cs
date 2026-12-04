using System;
using Controllers;
using Ricimi;
using TMPro;
using UnityEngine;

namespace UI
{
    /// <summary>
    /// Shown by <see cref="DecorPopup"/> when the player taps decor they can't afford yet. Says
    /// how many stars are missing and offers the one way to get them: winning the next level.
    /// </summary>
    public class NotEnoughStarsPopup : MonoBehaviour
    {
        [Tooltip("Body copy. Rewritten by Setup with the stars missing and the item's name.")]
        [SerializeField] private TextMeshProUGUI bodyText;

        private Action _onPlay;

        public void Setup(int missing, string itemTitle, Action onPlay)
        {
            _onPlay = onPlay;
            if (bodyText == null) return;

            string stars = missing == 1 ? "1 more star" : $"{missing} more stars";
            string unlock = string.IsNullOrEmpty(itemTitle) ? "" : $" to unlock {itemTitle}";
            bodyText.text = $"You need {stars}{unlock}.\nWin levels to earn stars. Play the next level now?";
        }

        /// <summary>Wired to the popup's main button.</summary>
        public void Play()
        {
            if (SoundController.Instance != null) SoundController.Instance.PlayButtonClickClip();

            Action next = _onPlay;
            _onPlay = null;

            var popup = GetComponent<Popup>();
            if (popup != null) popup.Close();

            next?.Invoke();
        }
    }
}
