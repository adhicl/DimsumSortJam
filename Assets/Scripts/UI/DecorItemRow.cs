using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// One decor item in <see cref="DecorPopup"/>: picture, name and a buy button with the
    /// star price. Once bought the button gives way to a "done" mark.
    /// </summary>
    public class DecorItemRow : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI costText;
        [Tooltip("The star next to the price. Spent stars fly out of it.")]
        [SerializeField] private Image costIcon;
        [SerializeField] private Button buyButton;

        [Tooltip("Dims the buy button while the player has too few stars. It stays tappable, so " +
                 "a tap can shake it as a 'not yet'.")]
        [SerializeField] private CanvasGroup buyGroup;
        [SerializeField] private float unaffordableAlpha = 0.6f;

        [SerializeField] private GameObject ownedMark;

        private Action _onBuy;

        public RectTransform BuyButton => buyButton != null ? (RectTransform)buyButton.transform : null;

        /// <summary>The item's picture: where spent stars fly to.</summary>
        public RectTransform Icon => icon != null ? icon.rectTransform : null;

        /// <summary>The star beside the price: where spent stars fly from.</summary>
        public Image CostIcon => costIcon;

        /// <summary>Shows a price without rebinding, e.g. counting down as stars are spent.</summary>
        public void ShowCost(int cost)
        {
            if (costText != null) costText.text = cost.ToString("N0");
        }

        /// <summary>Kills the buy button for good, e.g. while the bought row animates away.</summary>
        public void LockBuy()
        {
            _onBuy = null;
            if (buyButton != null) buyButton.interactable = false;
        }

        public void Bind(DecorCatalog.DecorItem item, bool owned, bool canAfford, Action onBuy)
        {
            _onBuy = onBuy;

            if (icon != null)
            {
                icon.sprite = item.icon;
                icon.enabled = item.icon != null;
                icon.preserveAspect = true;
            }
            if (titleText != null) titleText.text = item.title;
            if (costText != null) costText.text = item.cost.ToString("N0");

            if (buyButton != null)
            {
                buyButton.gameObject.SetActive(!owned);
                buyButton.onClick.RemoveAllListeners();
                buyButton.onClick.AddListener(() => _onBuy?.Invoke());
            }
            if (buyGroup != null) buyGroup.alpha = canAfford ? 1f : unaffordableAlpha;
            if (ownedMark != null) ownedMark.SetActive(owned);
        }
    }
}
