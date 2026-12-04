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
    /// - every action but Close opens the decor shop first, so the player sees the goal before
    /// playing for it.
    ///
    /// Between beats the card stays up showing only the last line of the latest beat still in
    /// force (<see cref="StoryBook.PinnedBeat"/>), so the player remembers what they're working
    /// toward. Tapping it opens the decor shop.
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
        [Tooltip("The decor area button on Home; pressing it opens the decor shop.")]
        [SerializeField] private Button decorButton;
        [SerializeField] private HomeDecorDisplay decorDisplay;

        [Header("Pinned goal")]
        [Tooltip("Card height while it only shows the goal line (the full height comes from the prefab). " +
                 "Needs the card anchored to the top.")]
        [SerializeField] private float compactHeight = 170f;
        [SerializeField] private float compactAvatarScale = 0.75f;
        [Tooltip("Message margin from the card's top and bottom edges while compact.")]
        [SerializeField] private float compactPadding = 28f;
        [Tooltip("Seconds between the little nudges the pinned card gives, to keep the goal in mind.")]
        [SerializeField] private float twitchEvery = 1f;
        [SerializeField] private float twitchDegrees = 1.5f;

        [Header("Timing")]
        [SerializeField] private float startDelay = 0.8f;
        [SerializeField] private float typingPerChar = 0.012f;
        [SerializeField] private Vector2 typingTime = new Vector2(0.5f, 1.1f);
        [SerializeField] private float readPerChar = 0.04f;
        [SerializeField] private Vector2 readTime = new Vector2(1.4f, 3.5f);
        [SerializeField] private float dropDistance = 60f;
        [Tooltip("Seconds per character as a line types itself out.")]
        [SerializeField] private float typewriterPerChar = 0.018f;

        private StoryBook.Beat _beat;
        private StoryBook.Beat _pinned;
        private bool _skip;
        private CanvasGroup _group;
        private Vector2 _restPosition;
        private Sequence _dots;
        private Tween _avatarSway;
        private Tween _buttonPulse;
        private Tween _typewriter;
        private Sequence _twitch;

        // The full layout, read from the prefab, to go back to from compact.
        private bool _canCompact;
        private bool _compact;
        private float _fullHeight;
        private Vector2 _messageOffsetMin, _messageOffsetMax;
        private TextAlignmentOptions _messageAlignment;

        private void Awake()
        {
            if (card != null)
            {
                _group = card.GetComponent<CanvasGroup>();
                if (_group == null) _group = card.gameObject.AddComponent<CanvasGroup>();
                _restPosition = card.anchoredPosition;
                card.gameObject.SetActive(false);

                _canCompact = Mathf.Approximately(card.anchorMin.y, card.anchorMax.y);
                _fullHeight = card.sizeDelta.y;
                if (messageText != null)
                {
                    var m = messageText.rectTransform;
                    _messageOffsetMin = m.offsetMin;
                    _messageOffsetMax = m.offsetMax;
                    _messageAlignment = messageText.alignment;
                }
            }
            if (actionButton != null) actionButton.onClick.AddListener(OnAction);
            if (skipButton != null) skipButton.onClick.AddListener(OnCardTapped);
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
            _avatarSway?.Kill();
            _buttonPulse?.Kill();
            _typewriter?.Kill();
            _twitch?.Kill();
        }

        /// <summary>
        /// Compact: only the goal line, a shorter card and a smaller portrait. Full: the room the
        /// message and its button need.
        /// </summary>
        private void SetCompact(bool compact, bool animate)
        {
            if (!_canCompact || messageText == null) return;
            if (compact == _compact && animate) return;
            _compact = compact;

            float d = animate ? 0.3f : 0f;
            float height = compact ? compactHeight : _fullHeight;
            card.DOSizeDelta(new Vector2(card.sizeDelta.x, height), d).SetEase(Ease.OutBack).SetLink(card.gameObject);

            Transform avatar = Avatar;
            if (avatar != null)
                avatar.DOScale(compact ? compactAvatarScale : 1f, d).SetEase(Ease.OutBack).SetLink(avatar.gameObject);

            var m = messageText.rectTransform;
            m.offsetMin = compact ? new Vector2(_messageOffsetMin.x, compactPadding) : _messageOffsetMin;
            m.offsetMax = compact ? new Vector2(_messageOffsetMax.x, -compactPadding) : _messageOffsetMax;
            messageText.alignment = compact ? TextAlignmentOptions.Left : _messageAlignment;

            StopTwitch();
            if (compact && twitchEvery > 0f)
            {
                // A small nudge now and then: the goal is still waiting.
                _twitch = DOTween.Sequence().SetLink(card.gameObject).SetLoops(-1)
                    .AppendInterval(twitchEvery)
                    .Append(card.DOPunchRotation(new Vector3(0f, 0f, twitchDegrees), 0.4f, 6, 0.5f))
                    .Join(card.DOPunchScale(new Vector3(0.015f, 0.015f, 0f), 0.4f, 6, 0.5f));
            }
        }

        // Stops the nudging, leaving the card upright and full size rather than mid-wobble.
        private void StopTwitch()
        {
            if (_twitch == null) return;
            _twitch.Kill();
            _twitch = null;
            card.localRotation = Quaternion.identity;
            card.localScale = Vector3.one;
        }

        // The speaker's picture: gently swaying while the card is up, bouncing as they "talk".
        private Transform Avatar => portrait != null ? portrait.transform.parent : null;

        private void StartAvatarSway()
        {
            Transform avatar = Avatar;
            if (avatar == null) return;
            _avatarSway?.Kill();
            avatar.localRotation = Quaternion.Euler(0f, 0f, -3f);
            _avatarSway = avatar.DOLocalRotate(new Vector3(0f, 0f, 3f), 1.4f)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(avatar.gameObject);
        }

        private void Talk()
        {
            if (portrait == null) return;
            Transform p = portrait.transform;
            p.DOKill(true);
            p.DOPunchScale(new Vector3(0.08f, 0.14f, 0f), 0.35f, 6, 0.5f).SetLink(p.gameObject);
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
                    else
                    {
                        // Nothing new to say: keep the current goal on show.
                        StoryBook.Beat pin = story.PinnedBeat(gameSetting);
                        if (pin != _pinned)
                        {
                            if (pin != null) yield return Pin(pin);
                            else
                            {
                                _pinned = null;
                                yield return Hide();
                            }
                        }
                    }
                }
                yield return wait;
            }
        }

        private bool IsQuiet()
        {
            if (Popup.AnyOpen || DecorPopup.IsOpen || HomeScene.RewardFlying) return false;
            if (StarGoal.ShopPendingId != null) return false; // Home is about to open the shop

            if (decorDisplay != null && decorDisplay.IsRevealing) return false;
            return FindFirstObjectByType<Transition>() == null;
        }

        private IEnumerator Tell(StoryBook.Beat beat)
        {
            _beat = beat;
            bool wasUp = _pinned != null && card.gameObject.activeSelf;
            _pinned = null;
            SetCompact(false, wasUp);
            messageText.text = "";
            SetTyping(false);
            actionButton.gameObject.SetActive(false);
            if (wasUp)
            {
                // The pinned card is already there: it just perks up for the new message.
                card.DOPunchScale(new Vector3(0.06f, 0.06f, 0f), 0.35f, 6, 0.6f).SetLink(card.gameObject);
                Talk();
            }
            else yield return Show();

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

                // The line arrives, typing itself out; tapping finishes it at once.
                messageText.text = line;
                messageText.alpha = 1f;
                messageText.maxVisibleCharacters = 0;
                _typewriter?.Kill();
                int visible = 0;
                _typewriter = DOTween.To(() => visible, x =>
                    {
                        visible = x;
                        messageText.maxVisibleCharacters = x;
                    }, line.Length, Mathf.Min(line.Length * typewriterPerChar, 1.2f))
                    .SetEase(Ease.Linear).SetLink(messageText.gameObject);
                Talk();
                card.DOKill(true);
                card.DOPunchScale(new Vector3(0.03f, 0.03f, 0f), 0.25f, 6, 0.6f).SetLink(card.gameObject);
                if (SoundController.Instance != null) SoundController.Instance.PlayBubbleSoundClips();

                if (i < lines.Length - 1)
                {
                    _skip = false;
                    yield return WaitOrSkip(Mathf.Clamp(line.Length * readPerChar, readTime.x, readTime.y));
                }
                _typewriter?.Complete();
            }

            if (_beat != beat) yield break;
            if (actionLabel != null) actionLabel.text = string.IsNullOrEmpty(beat.buttonLabel) ? "OK" : beat.buttonLabel;
            Transform button = actionButton.transform;
            button.gameObject.SetActive(true);
            button.localScale = Vector3.zero;
            _buttonPulse?.Kill();
            _buttonPulse = DOTween.Sequence().SetLink(button.gameObject)
                .Append(button.DOScale(1f, 0.35f).SetEase(Ease.OutBack))
                .Append(button.DOScale(1.07f, 0.6f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));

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
            _buttonPulse?.Kill();

            if (SoundController.Instance != null) SoundController.Instance.PlayButtonClickClip();
            gameSetting.MarkStorySeen(beat.id);
            gameSetting.SaveData();

            // The card stays as a reminder of the goal; any action but Close opens the shop,
            // where the player can buy it or choose to play for the stars.
            ShowPinned(beat);
            if (beat.action != StoryBook.ButtonAction.Close) OpenDecor();
        }

        // Mid-message a tap skips ahead; on the pinned goal it opens the decor shop.
        private void OnCardTapped()
        {
            if (_beat != null)
            {
                _skip = true;
                return;
            }
            if (_pinned == null) return;
            if (SoundController.Instance != null) SoundController.Instance.PlayButtonClickClip();
            card.DOKill(true);
            card.DOPunchScale(new Vector3(0.05f, 0.05f, 0f), 0.25f, 6, 0.6f).SetLink(card.gameObject);
            OpenDecor();
        }

        // Drops the card in (if it isn't up) showing just the goal line.
        private IEnumerator Pin(StoryBook.Beat beat)
        {
            bool wasUp = card.gameObject.activeSelf && _group.alpha > 0.5f;
            ShowPinned(beat);
            if (!wasUp) yield return Show();
        }

        private void ShowPinned(StoryBook.Beat beat)
        {
            _pinned = beat;
            SetTyping(false);
            _typewriter?.Kill();
            _buttonPulse?.Kill();
            actionButton.gameObject.SetActive(false);
            string[] lines = beat.messages ?? new string[0];
            messageText.text = lines.Length > 0 ? lines[lines.Length - 1] : "";
            messageText.maxVisibleCharacters = 99999;
            messageText.alpha = 1f;
            _group.blocksRaycasts = true;
            SetCompact(true, card.gameObject.activeSelf);
        }

        private void OpenDecor()
        {
            if (decorButton != null) decorButton.onClick.Invoke();
        }

        private IEnumerator Show()
        {
            card.DOKill(true);
            card.gameObject.SetActive(true);
            card.localScale = Vector3.one;
            card.anchoredPosition = _restPosition + new Vector2(0f, dropDistance);
            card.localRotation = Quaternion.Euler(0f, 0f, -4f);
            card.localScale = new Vector3(0.85f, 0.85f, 1f);
            _group.alpha = 0f;
            _group.blocksRaycasts = true;
            if (SoundController.Instance != null) SoundController.Instance.PlayOpenPopupClip();
            // Drops in, overshoots and wobbles upright like a bubble landing.
            DOTween.Sequence().SetLink(card.gameObject)
                .Append(card.DOAnchorPos(_restPosition, 0.4f).SetEase(Ease.OutBack, 1.6f))
                .Join(card.DOScale(1f, 0.45f).SetEase(Ease.OutElastic, 1f, 0.5f))
                .Join(card.DOLocalRotate(Vector3.zero, 0.6f).SetEase(Ease.OutElastic, 1f, 0.4f))
                .Join(_group.DOFade(1f, 0.25f));
            StartAvatarSway();
            yield return new WaitForSeconds(0.3f);
        }

        private IEnumerator Hide()
        {
            StopTwitch();
            SetTyping(false);
            _buttonPulse?.Kill();
            _typewriter?.Complete();
            _group.blocksRaycasts = false;
            card.DOKill(true);
            yield return DOTween.Sequence().SetLink(card.gameObject)
                .Append(card.DOAnchorPos(_restPosition + new Vector2(0f, dropDistance), 0.25f).SetEase(Ease.InBack))
                .Join(_group.DOFade(0f, 0.25f))
                .WaitForCompletion();
            // A new beat (or a pinned goal) may have come up meanwhile; leave its card up.
            if (_beat == null && _pinned == null) card.gameObject.SetActive(false);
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
