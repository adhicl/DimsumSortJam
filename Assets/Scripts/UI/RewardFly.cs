using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace UI
{
    /// <summary>
    /// Flies a reward into its pill: copies of the pill's icon pop out at a point, scatter, hang
    /// for a moment, then fly into the icon. Each landing reports its share of the amount, so the
    /// caller can tick its counter up as they arrive. Used by the win screen (collection coins)
    /// and by Home (the level's coins and star).
    /// </summary>
    public static class RewardFly
    {
        public struct Options
        {
            public int maxPieces;
            public float size;      // starting size, relative to the target icon
            public float spread;    // scatter radius, in the layer's units
            public float flight;    // seconds from the scatter into the icon
            public float stagger;   // seconds between pieces
            public float hold;      // seconds the pieces hang after scattering
            public bool spin;

            public static Options Coins => new Options
                { maxPieces = 12, size = 1f, spread = 170f, flight = 0.7f, stagger = 0.05f, hold = 0.25f };

            public static Options Stars => new Options
                { maxPieces = 5, size = 1.5f, spread = 170f, flight = 0.7f, stagger = 0.15f, hold = 0.45f, spin = true };
        }

        /// <summary>
        /// Sends <paramref name="amount"/> from <paramref name="fromWorld"/> to the target icon,
        /// split over at most <see cref="Options.maxPieces"/> sprites. Returns the seconds until
        /// the last one lands.
        /// </summary>
        public static float Burst(RectTransform layer, Image target, Vector3 fromWorld, int amount,
            Options options, Action<int> onLand)
        {
            if (layer == null || amount <= 0)
            {
                if (amount > 0) onLand?.Invoke(amount);
                return 0f;
            }

            int pieces = Mathf.Clamp(amount, 1, Mathf.Max(1, options.maxPieces));
            int each = amount / pieces;
            int remainder = amount - each * pieces;
            Vector3 from = layer.InverseTransformPoint(fromWorld);
            Vector3 to = target != null ? layer.InverseTransformPoint(target.transform.position) : from;
            float iconSize = target != null ? ((RectTransform)target.transform).rect.height : 72f;
            float size = options.size <= 0f ? 1f : options.size;
            float last = 0f;

            for (int i = 0; i < pieces; i++)
            {
                int value = each + (i < remainder ? 1 : 0);
                var go = new GameObject("Flying Reward", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(layer, false);
                rt.SetAsLastSibling();
                rt.sizeDelta = Vector2.one * iconSize * size;
                var image = go.GetComponent<Image>();
                image.sprite = target != null ? target.sprite : null;
                image.preserveAspect = true;
                image.raycastTarget = false;

                Vector3 scatter = from + (Vector3)(Random.insideUnitCircle * (pieces > 1 ? options.spread : 0f));
                rt.localPosition = from;
                rt.localScale = Vector3.zero;

                float delay = i * options.stagger;
                var seq = DOTween.Sequence().SetLink(go);
                seq.AppendInterval(delay);
                seq.Append(rt.DOScale(1f, 0.25f).SetEase(Ease.OutBack));
                seq.Join(rt.DOLocalMove(scatter, 0.3f).SetEase(Ease.OutQuad));
                if (options.spin) seq.Join(rt.DOLocalRotate(new Vector3(0f, 0f, 360f), 0.45f, RotateMode.FastBeyond360));
                seq.AppendInterval(options.hold);
                seq.Append(rt.DOLocalMove(to, options.flight).SetEase(Ease.InQuad));
                seq.Join(rt.DOScale(1f / size, options.flight).SetEase(Ease.InQuad));
                seq.AppendCallback(() =>
                {
                    onLand?.Invoke(value);
                    UnityEngine.Object.Destroy(go);
                });
                last = Mathf.Max(last, delay + 0.3f + options.hold + options.flight);
            }
            return last;
        }

        /// <summary>The "Icon" image of a pill, found from the pill's value label.</summary>
        public static Image PillIcon(Component label)
        {
            if (label == null || label.transform.parent == null) return null;
            Transform icon = label.transform.parent.Find("Icon");
            return icon != null ? icon.GetComponent<Image>() : null;
        }
    }
}
