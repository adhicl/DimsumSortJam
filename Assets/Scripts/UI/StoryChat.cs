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
    /// Tells the <see cref="StoryBook"/> on Home: a message card drops in under the top bar, like
    /// an incoming chat, and the speaker's lines arrive one at a time - a moment of "typing..."
    /// dots, then the line. After the last line a button appears that does the beat's action
    /// (play the next level, open the decor shop, or just close).
    ///
    /// Waits for a quiet moment before speaking: no popup open, no decor arriving in the
    /// diorama, no scene change under way. Tapping the card skips ahead to the next line.
    /// </summary>
    public class StoryChat : MonoBehaviour
    {
        [SerializeField] private GameSetting gameSetting;
        [SerializeField] private StoryBook story;
        [SerializeField] private DecorCatalog catalog;

        [Header("Card")]
        [Tooltip("The card that drops in. Hidden while nothing is being told.")]
        [SerializeField] private RectTransform card;
        [SerializeField] private Image portrait;
        [SerializeField] private TextMeshProUGUI nameText;
        [SerializeField] private TextMeshProUGUI messageText;
        [Tooltip("Shown while the next line is being 'typed'. Its children bob in turn.")]
        [SerializeField] private RectTransform typingDots;
        [SerializeField] private Button actionButton;
        [SerializeField] private TextMeshProUGUI actionLabel;
        [Tooltip("Tap target covering the card, to skip to the next line.")]
        [SerializeField] private Button skipButton;

        [Header("What the button opens")]
        [SerializeField] private PlayButton playButton;
        [Tooltip("The decor area button on Home; pressing it opens the decor shop.")]
        [SerializeField] private Button decorButton;
        [SerializeField] private HomeDecorDisplay decorDisplay;

        [Header("Timing")]
        [SerializeField] private float startDelay = 0.8f;
        [SerializeField] private float typingPerChar = 0.012f;
        [SerializeField] private Vector2 typingTime = new Vector2(0.5f, 1.1f);
        [SerializeField] private float readPerChar = 0.04f;
        [SerializeField] private Vector2 readTime = new Vector2(1.4f, 3.5f);
        [SerializeField] private float dropDistance = 60f;

        private StoryBook.Beat _beat;
        private bool _skip;
        private CanvasGroup _group;
        private Vector2 _restPosition;
        private Sequence _dots;

        private void Awake()
        {
            if (card != null)
            {
                _group = card.GetComponent<CanvasGroup>();
                if (_group == null) _group = card.gameObject.AddComponent<CanvasGroup>();
                _restPosition = card.anchoredPosition;
                card.gameObject.SetActive(false);
            }
            if (actionButton != null) actionButton.onClick.AddListener(OnAction);
            if (skipButton != null) skipButton.onClick.AddListener(() => _skip = true);
        }

        private void Start()
        {
            if (story == null || gameSetting == null || card == null) return;
            if (portrait != null && story.speakerPortrait != null) portrait.sprite = story.speakerPortrait;
            if (nameText != null) nameText.text = story.speakerName;
            StartCoroutine(Watch());
        }

        private void OnDestroy()
        {
            _dots?.Kill();
        }

        // Checks for a beat to tell whenever nothing is being told.
        private IEnumerator Watch()
        {
            yield return new WaitForSeconds(startDelay);
            var wait = new WaitForSeconds(0.4f);
            while (true)
            {
                if (_beat == null && IsQuiet())
                {
                    StoryBook.Beat next = story.NextBeat(gameSetting);
                    if (next != null) yield return Tell(next);
                }
                yield return wait;
            }
        }

        private bool IsQuiet()
        {
            if (Popup.AnyOpen || DecorPopup.IsOpen || HomeScene.RewardFlying) return false;
            if (decorDisplay != null && decorDisplay.IsRevealing) return false;
            return FindFirstObjectByType<Transition>() == null;
        }

        private IEnumerator Tell(StoryBook.Beat beat)
        {
            _beat = beat;
            messageText.text = "";
            SetTyping(false);
            actionButton.gameObject.SetActive(false);
            yield return Show();

            string[] lines = beat.messages ?? new string[0];
            for (int i = 0; i < lines.Length; i++)
            {
                if (_beat != beat) yield break;
                if (!StoryBook.IsCurrent(beat, gameSetting))
                {
                    // Overtaken mid-way (e.g. the item was bought through the decor button).
                    _beat = null;
                    yield return Hide();
                    yield break;
                }
                string line = lines[i] ?? "";

                // "Typing..." - the old line clears and the dots bob for a moment.
                _skip = false;
                if (i > 0) yield return messageText.DOFade(0f, 0.15f).SetLink(messageText.gameObject).WaitForCompletion();
                messageText.text = "";
                SetTyping(true);
                yield return WaitOrSkip(Mathf.Clamp(line.Length * typingPerChar, typingTime.x, typingTime.y));
                SetTyping(false);

                // The line arrives.
                messageText.text = line;
                messageText.alpha = 0f;
                messageText.DOFade(1f, 0.2f).SetLink(messageText.gameObject);
                card.DOKill(true);
                card.DOPunchScale(new Vector3(0.03f, 0.03f, 0f), 0.25f, 6, 0.6f).SetLink(card.gameObject);
                if (SoundController.Instance != null) SoundController.Instance.PlayBubbleSoundClips();

                if (i < lines.Length - 1)
                {
                    _skip = false;
                    yield return WaitOrSkip(Mathf.Clamp(line.Length * readPerChar, readTime.x, readTime.y));
                }
            }

            if (_beat != beat) yield break;
            if (actionLabel != null) actionLabel.text = string.IsNullOrEmpty(beat.buttonLabel) ? "OK" : beat.buttonLabel;
            Transform button = actionButton.transform;
            button.gameObject.SetActive(true);
            button.localScale = Vector3.zero;
            button.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetLink(button.gameObject);

            // Wait for the button - or for the beat to go stale (e.g. the player bought the
            // item through the decor button instead), in which case it quietly bows out.
            while (_beat == beat)
            {
                if (!StoryBook.IsCurrent(beat, gameSetting))
                {
                    _beat = null;
                    yield return Hide();
                    yield break;
                }
                yield return null;
            }
        }

        // Waits, holding still while a popup covers the card so no line is missed.
        private IEnumerator WaitOrSkip(float seconds)
        {
            float left = seconds;
            while (left > 0f && !_skip)
            {
                if (!Popup.AnyOpen && !DecorPopup.IsOpen) left -= Time.deltaTime;
                yield return null;
            }
            _skip = false;
        }

        private void OnAction()
        {
            StoryBook.Beat beat = _beat;
            if (beat == null) return;
            _beat = null;

            if (SoundController.Instance != null) SoundController.Instance.PlayButtonClickClip();
            gameSetting.MarkStorySeen(beat.id);
            gameSetting.SaveData();

            StartCoroutine(Hide());
            switch (beat.action)
            {
                case StoryBook.ButtonAction.PlayNextLevel:
                    PlayNextLevel();
                    break;
                case StoryBook.ButtonAction.OpenDecor:
                    OpenDecor();
                    break;
                case StoryBook.ButtonAction.OpenDecorOrPlay:
                    if (CanAffordOfferedDecor()) OpenDecor();
                    else PlayNextLevel();
                    break;
            }
        }

        private void PlayNextLevel()
        {
            if (playButton != null) playButton.GoToNextScene();
        }

        private void OpenDecor()
        {
            if (decorButton != null) decorButton.onClick.Invoke();
        }

        // Something in the current area that the story has unlocked, isn't bought, and fits the
        // player's stars.
        private bool CanAffordOfferedDecor()
        {
            DecorCatalog.DecorArea area = catalog != null ? catalog.CurrentArea(gameSetting) : null;
            if (area == null) return false;
            foreach (var item in area.items)
            {
                if (gameSetting.HasDecor(item.id) || !story.IsDecorUnlocked(item.id, gameSetting)) continue;
                if (DecorCatalog.CanAfford(item, gameSetting)) return true;
            }
            return false;
        }

        private IEnumerator Show()
        {
            card.DOKill(true);
            card.gameObject.SetActive(true);
            card.localScale = Vector3.one;
            card.anchoredPosition = _restPosition + new Vector2(0f, dropDistance);
            _group.alpha = 0f;
            _group.blocksRaycasts = true;
            if (SoundController.Instance != null) SoundController.Instance.PlayOpenPopupClip();
            DOTween.Sequence().SetLink(card.gameObject)
                .Append(card.DOAnchorPos(_restPosition, 0.35f).SetEase(Ease.OutBack))
                .Join(_group.DOFade(1f, 0.25f));
            yield return new WaitForSeconds(0.3f);
        }

        private IEnumerator Hide()
        {
            SetTyping(false);
            _group.blocksRaycasts = false;
            card.DOKill(true);
            yield return DOTween.Sequence().SetLink(card.gameObject)
                .Append(card.DOAnchorPos(_restPosition + new Vector2(0f, dropDistance), 0.25f).SetEase(Ease.InBack))
                .Join(_group.DOFade(0f, 0.25f))
                .WaitForCompletion();
            // A new beat may have started meanwhile; leave its card up.
            if (_beat == null) card.gameObject.SetActive(false);
        }

        // The dots bob one after another while "typing".
        private void SetTyping(bool on)
        {
            if (typingDots == null) return;
            _dots?.Kill();
            _dots = null;
            typingDots.gameObject.SetActive(on);
            if (!on) return;

            _dots = DOTween.Sequence().SetLink(typingDots.gameObject).SetLoops(-1);
            for (int i = 0; i < typingDots.childCount; i++)
            {
                var dot = (RectTransform)typingDots.GetChild(i);
                dot.anchoredPosition = new Vector2(dot.anchoredPosition.x, 0f);
                _dots.Insert(i * 0.15f, dot.DOAnchorPosY(12f, 0.2f).SetEase(Ease.OutQuad).SetLoops(2, LoopType.Yoyo));
            }
            _dots.AppendInterval(0.25f);
        }
    }
}
