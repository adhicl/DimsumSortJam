using Commons;
using TMPro;
using UnityEngine;

namespace UI
{
    /// <summary>
    /// Keeps a coin pill's number on the player's real balance, for top bars no other script
    /// fills in (the pause popup). Popups that animate their own coins (win, out of moves) don't
    /// need it.
    /// </summary>
    public class CoinPill : MonoBehaviour
    {
        [SerializeField] private GameSetting gameSetting;
        [SerializeField] private TextMeshProUGUI label;

        private float _nextRefresh;

        private void Reset()
        {
            var value = transform.Find("Label-Value");
            if (value != null) label = value.GetComponent<TextMeshProUGUI>();
        }

        private void OnEnable()
        {
            Refresh();
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextRefresh) Refresh();
        }

        private void Refresh()
        {
            _nextRefresh = Time.unscaledTime + 0.5f;
            if (gameSetting != null && label != null) label.text = gameSetting.totalGold.ToString("N0");
        }
    }
}
