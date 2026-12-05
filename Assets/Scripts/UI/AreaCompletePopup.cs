using System.Collections.Generic;
using Controllers;
using DG.Tweening;
using Ricimi;
using TMPro;
using UI.Juice;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// The celebration for finishing a decor area, opened on Home by <see cref="DecorAreaButton"/>
    /// once the last piece has landed. The bonus (<see cref="DecorCatalog.AreaCompletePowerupBonus"/>
    /// of every power-up) was already paid and saved by the purchase that finished the area; this
    /// is only the show:
    ///
    /// 1. The chest drops onto the popup and bounces.
    /// 2. It shakes as if something wants out, then bursts: confetti, sparkles, a spinning shine.
    /// 3. The four power-ups pop out of the chest and arc into their places, each counting up to
    ///    its amount.
    /// 4. Claim comes in and breathes. Pressing it flies the power-ups into the Play button, where
    ///    they will be used, and closes the popup.
    /// </summary>
    public class AreaCompletePopup : MonoBehaviour, IOwnsRevealAnimation
    {
        [SerializeField] private TextMeshProUGUI titleLabel;
        [SerializeField] private TextMeshProUGUI bodyLabel;
        [Tooltip("{0} is the area's name.")]
        [SerializeField] private string bodyFormat = "You finished decorating <color=#E8457E>{0}</color>!\nHere's a thank-you gift:";

        [Header("Chest")]
        [SerializeField] private RectTransform chest;
        [Tooltip("Spins slowly behind the chest once it bursts.")]
        [SerializeField] private RectTransform shine;

        [Header("Rewards")]
        [Tooltip("One per power-up, laid out by hand (no layout group) so they can fly out of the chest.")]
        [SerializeField] private RectTransform[] rewardItems;
        [SerializeField] private TextMeshProUGUI[] rewardAmounts;

        [Header("Claim")]
        [Tooltip("Wrapper around the claim button - scaled instead of the button, whose Animator owns its scale.")]
        [SerializeField] private CanvasGroup buttonHolder;
        [SerializeField] private Button claimButton;

        [Header("Effects")]
        [SerializeField] private GameObject confettiPrefab;
        [SerializeField] private Sprite[] sparkleSprites;
        [SerializeField] private int sparkleCount = 14;
        [SerializeField] private float sparkleSize = 70f;
        [SerializeField] private float sparkleDistance = 380f;

        private Sequence _reveal;
        private Tween _shineSpin;
        private int _amount = DecorCatalog.AreaCompletePowerupBonus;
        private bool _claimed;
        private readonly List<GameObject> _spawned = new List<GameObject>();

        public void Setup(string areaTitle, int amountEach)
        {
            _amount = amountEach;
            if (bodyLabel != null)
            {
                string name = string.IsNullOrEmpty(areaTitle) ? "this area" : areaTitle;
                bodyLabel.text = string.Format(bodyFormat, name);
            }
        }

        private void Awake()
        {
            if (claimButton != null) claimButton.onClick.AddListener(Claim);
        }

        private void Start()
        {
            PlayReveal();
        }

        private void OnDestroy()
        {
            _reveal?.Kill();
            _shineSpin?.Kill();
            foreach (var go in _spawned) if (go != null) Destroy(go);
        }

        // ---------------------------------------------------------------- reveal

        private void PlayReveal()
        {
            // Everything hidden in this frame, so nothing flashes at full size first.
            var homes = new Vector3[rewardItems != null ? rewardItems.Length : 0];
            for (int i = 0; i < homes.Length; i++)
            {
                if (rewardItems[i] == null) continue;
                // Local, not world: the popup's own open animation is still scaling it right now.
                homes[i] = rewardItems[i].localPosition;
                rewardItems[i].localScale = Vector3.zero;
                if (i < rewardAmounts.Length && rewardAmounts[i] != null) rewardAmounts[i].text = "x0";
            }

            Vector2 chestHome = chest != null ? chest.anchoredPosition : Vector2.zero;
            if (chest != null)
            {
                chest.localScale = Vector3.zero;
                chest.anchoredPosition = chestHome + new Vector2(0f, 420f);
            }
            if (shine != null) shine.localScale = Vector3.zero;
            if (bodyLabel != null) bodyLabel.transform.localScale = Vector3.zero;
            if (buttonHolder != null)
            {
                buttonHolder.alpha = 0f;
                buttonHolder.interactable = false;
                buttonHolder.blocksRaycasts = false;
                buttonHolder.transform.localScale = Vector3.one * 0.5f;
            }

            _reveal = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);

            // 1. The chest drops in and bounces, just behind the popup's own open animation.
            float t = 0.3f;
            if (chest != null)
            {
                _reveal.Insert(t, chest.DOScale(1f, 0.25f).SetEase(Ease.OutQuad));
                _reveal.Insert(t, chest.DOAnchorPos(chestHome, 0.55f).SetEase(Ease.OutBounce));
                _reveal.InsertCallback(t + 0.3f, () => Sound(s => s.PlayDecorLand()));
                // Squash on the landing, then spring back.
                _reveal.Insert(t + 0.55f, chest.DOScale(new Vector3(1.2f, 0.8f, 1f), 0.08f).SetEase(Ease.OutQuad));
                _reveal.Insert(t + 0.63f, chest.DOScale(1f, 0.35f).SetEase(Ease.OutElastic));
            }

            if (bodyLabel != null)
                _reveal.Insert(t + 0.5f, bodyLabel.transform.DOScale(1f, 0.35f).SetEase(Ease.OutBack));

            // 2. It rattles, swelling, as if something wants out...
            t += 1.1f;
            if (chest != null)
            {
                _reveal.InsertCallback(t, () => Sound(s => s.PlayWhooshSoundClips()));
                _reveal.Insert(t, chest.DOShakeRotation(0.6f, new Vector3(0f, 0f, 18f), 22, 0f, true));
                _reveal.Insert(t, chest.DOScale(1.18f, 0.6f).SetEase(Ease.InQuad));
            }

            // ...and bursts.
            t += 0.6f;
            _reveal.InsertCallback(t, Burst);
            if (chest != null)
            {
                _reveal.Insert(t, chest.DOScale(0.9f, 0.08f).SetEase(Ease.OutQuad));
                _reveal.Insert(t + 0.08f, chest.DOScale(1f, 0.5f).SetEase(Ease.OutElastic));
            }
            if (shine != null)
                _reveal.Insert(t, shine.DOScale(1f, 0.45f).SetEase(Ease.OutBack, 2f));

            // 3. The power-ups pop out of the chest one by one and arc into place.
            t += 0.25f;
            for (int i = 0; i < homes.Length; i++)
            {
                RectTransform item = rewardItems[i];
                if (item == null) continue;
                TextMeshProUGUI amount = i < rewardAmounts.Length ? rewardAmounts[i] : null;
                Vector3 home = homes[i];
                float at = t + i * 0.16f;

                _reveal.InsertCallback(at, () =>
                {
                    item.localPosition = chest != null && item.parent != null
                        ? item.parent.InverseTransformPoint(chest.position)
                        : home;
                    Sound(s => s.PlayBubbleSoundClips());
                });
                _reveal.Insert(at, item.DOLocalJump(home, 160f, 1, 0.5f).SetEase(Ease.OutQuad));
                _reveal.Insert(at, item.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 2f));
                _reveal.Insert(at, item.DOLocalRotate(new Vector3(0f, 0f, 360f), 0.5f, RotateMode.FastBeyond360).SetEase(Ease.OutCubic));

                if (amount != null)
                {
                    int shown = 0;
                    _reveal.Insert(at + 0.45f, DOTween.To(() => shown, x =>
                    {
                        shown = x;
                        amount.text = "x" + x;
                    }, _amount, 0.3f));
                    _reveal.Insert(at + 0.75f, item.DOPunchScale(Vector3.one * 0.25f, 0.3f, 6, 0.6f));
                }
            }

            // 4. Claim, once everything has landed.
            t += homes.Length * 0.16f + 0.9f;
            _reveal.InsertCallback(t, () => Sound(s => s.PlaySuccessClip()));
            if (buttonHolder != null)
            {
                _reveal.InsertCallback(t, () =>
                {
                    buttonHolder.interactable = true;
                    buttonHolder.blocksRaycasts = true;
                });
                _reveal.Insert(t, buttonHolder.DOFade(1f, 0.25f));
                _reveal.Insert(t, buttonHolder.transform.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 2f));
                _reveal.InsertCallback(t + 0.45f, () =>
                {
                    if (!_claimed && buttonHolder != null) ScaleJuice.For(buttonHolder).Pulse(0.06f, 1.1f);
                });
            }
        }

        // The chest gives: confetti from the top, sparkles out of the chest, the shine starts turning.
        private void Burst()
        {
            Sound(s => s.PlayDecorComplete());
            SpawnConfetti(0f);
            DOVirtual.DelayedCall(0.45f, () => SpawnConfetti(0.35f)).SetUpdate(true).SetLink(gameObject);
            SpawnSparkles();

            if (shine != null)
            {
                _shineSpin = shine.DOLocalRotate(new Vector3(0f, 0f, -360f), 9f, RotateMode.FastBeyond360)
                    .SetEase(Ease.Linear).SetLoops(-1).SetUpdate(true).SetLink(shine.gameObject);
            }
        }

        // ---------------------------------------------------------------- claim

        /// <summary>
        /// Wired in code to the claim button. The bonus is already in the save, so this only
        /// sends the icons off to the Play button and closes.
        /// </summary>
        public void Claim()
        {
            if (_claimed) return;
            _claimed = true;
            Sound(s => s.PlayButtonClickClip());

            _reveal?.Complete();
            if (claimButton != null) claimButton.interactable = false;
            if (buttonHolder != null)
            {
                buttonHolder.blocksRaycasts = false;
                buttonHolder.DOFade(0f, 0.2f).SetUpdate(true).SetLink(gameObject);
            }

            var play = FindFirstObjectByType<PlayButton>();
            Transform target = play != null ? play.transform : null;
            float last = 0f;

            if (rewardItems != null)
            {
                for (int i = 0; i < rewardItems.Length; i++)
                {
                    RectTransform item = rewardItems[i];
                    if (item == null) continue;
                    item.DOKill(true);
                    float delay = i * 0.08f;
                    var seq = DOTween.Sequence().SetUpdate(true).SetLink(item.gameObject).SetDelay(delay);
                    seq.Append(item.DOScale(1.25f, 0.12f).SetEase(Ease.OutQuad));
                    if (target != null)
                    {
                        // The popup's root scales with the screen; the icons ride above it all.
                        item.SetParent(transform, true);
                        item.SetAsLastSibling();
                        seq.Append(item.DOJump(target.position, 120f * item.lossyScale.y, 1, 0.5f).SetEase(Ease.InQuad));
                        seq.Join(item.DOScale(0.4f, 0.5f).SetEase(Ease.InQuad));
                    }
                    else
                    {
                        seq.Append(item.DOScale(0f, 0.25f).SetEase(Ease.InBack));
                    }
                    last = Mathf.Max(last, delay + (target != null ? 0.62f : 0.37f));
                }
            }

            DOVirtual.DelayedCall(last, () =>
            {
                if (target != null)
                {
                    ScaleJuice.For(target).Punch(0.25f, 0.4f);
                    Sound(s => s.PlaySuccessClip());
                }
                if (rewardItems != null) foreach (var item in rewardItems) if (item != null) item.gameObject.SetActive(false);

                var popup = GetComponent<Popup>();
                if (popup != null) popup.Close();
                else Destroy(gameObject);
            }).SetUpdate(true).SetLink(gameObject);
        }

        // ---------------------------------------------------------------- effects

        private void SpawnConfetti(float xOffset)
        {
            if (confettiPrefab == null) return;
            var rect = (RectTransform)transform;

            GameObject fx = Instantiate(confettiPrefab, rect, false);
            _spawned.Add(fx);
            Rect r = rect.rect;
            fx.transform.position = rect.TransformPoint(new Vector3(r.center.x + r.width * xOffset * 0.5f, r.yMax, 0f));

            // Authored in world units (its scaling ignores the canvas): size it to the popup.
            var first = fx.GetComponentInChildren<ParticleSystem>();
            float authoredWidth = first != null ? Mathf.Max(0.01f, first.shape.scale.x) : 4f;
            float width = r.width * rect.lossyScale.x;
            fx.transform.localScale = Vector3.one * (width * 1.05f / authoredWidth);

            // In front of the whole canvas, popup included.
            Canvas canvas = GetComponentInParent<Canvas>();
            foreach (var renderer in fx.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (canvas == null) break;
                Canvas root = canvas.rootCanvas;
                renderer.sortingLayerID = root.sortingLayerID;
                renderer.sortingOrder = Mathf.Max(renderer.sortingOrder, root.sortingOrder + 10);
            }

            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true)) ps.Play(false);
            Destroy(fx, 4f);
        }

        private void SpawnSparkles()
        {
            if (chest == null || sparkleSprites == null || sparkleSprites.Length == 0) return;

            Transform parent = chest.parent;
            Vector2 origin = chest.anchoredPosition;
            for (int i = 0; i < sparkleCount; i++)
            {
                var go = new GameObject("Sparkle", typeof(RectTransform), typeof(Image));
                _spawned.Add(go);
                var rt = (RectTransform)go.transform;
                rt.SetParent(parent, false);
                rt.SetSiblingIndex(chest.GetSiblingIndex());
                rt.anchorMin = rt.anchorMax = chest.anchorMin;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = origin;
                float size = sparkleSize * Random.Range(0.6f, 1.3f);
                rt.sizeDelta = new Vector2(size, size);
                rt.localScale = Vector3.zero;

                var image = go.GetComponent<Image>();
                image.sprite = sparkleSprites[Random.Range(0, sparkleSprites.Length)];
                image.preserveAspect = true;
                image.raycastTarget = false;

                float angle = (i + Random.Range(-0.3f, 0.3f)) / sparkleCount * Mathf.PI * 2f;
                Vector2 to = origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * sparkleDistance * Random.Range(0.6f, 1.1f);
                float life = Random.Range(0.6f, 0.9f);

                DOTween.Sequence().SetUpdate(true).SetLink(go)
                    .Append(rt.DOAnchorPos(to, life).SetEase(Ease.OutCubic))
                    .Join(rt.DOScale(1f, life * 0.35f).SetEase(Ease.OutBack))
                    .Join(rt.DOLocalRotate(new Vector3(0f, 0f, Random.Range(-270f, 270f)), life, RotateMode.FastBeyond360))
                    .Insert(life * 0.55f, image.DOFade(0f, life * 0.45f))
                    .OnComplete(() => Destroy(go));
            }
        }

        private static void Sound(System.Action<SoundController> play)
        {
            if (SoundController.Instance != null) play(SoundController.Instance);
        }
    }
}
