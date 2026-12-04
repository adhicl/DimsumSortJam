using System;
using System.Collections;
using System.Collections.Generic;
using Commons;
using Controllers;
using DG.Tweening;
using UnityEngine;

namespace UI
{
    /// <summary>
    /// Shows only the decor the player owns in a home diorama. Sits on the diorama's root,
    /// next to <see cref="HomeDiorama"/>.
    ///
    /// Each <see cref="Piece"/> ties a decor id from <see cref="DecorCatalog"/> to the objects
    /// it adds. Owned pieces are simply there when Home opens. A piece bought while Home is open
    /// is revealed once the decor popup closes, so the player sees it arrive: each prop drops in
    /// with a squash, a puff of VFX and a pop sound.
    ///
    /// A piece can replace an earlier one (the upgraded cart replaces the basic cart): the old
    /// props shrink away in a poof before the new ones drop in. A piece can also give the chef a
    /// place to cook: the chef idles in the middle until then, walks over (hopping up if the spot
    /// is raised) and cooks there with smoke rising.
    ///
    /// Runs in Play mode only: the editor preview shows every piece, so the diorama can be
    /// arranged with everything visible.
    /// </summary>
    public class HomeDecorDisplay : MonoBehaviour
    {
        [Serializable]
        public class Piece
        {
            [Tooltip("The decor item's id in the DecorCatalog.")]
            public string decorId;

            [Tooltip("Shown once the item is bought. Their direct children pop in one by one.")]
            public GameObject[] roots;

            [Tooltip("Hidden once the item is bought - e.g. the basic cart an upgrade replaces.")]
            public GameObject[] replaces;

            [Tooltip("Optional: where the chef cooks once this is bought.")]
            public Transform chefSpot;
        }

        [SerializeField] private GameSetting gameSetting;
        [SerializeField] private List<Piece> pieces = new List<Piece>();

        [Header("Chef")]
        [SerializeField] private Animator chef;
        [SerializeField] private Transform chefIdleSpot;
        [SerializeField] private string idleState = "Idle";
        [SerializeField] private string walkState = "Walk";
        [SerializeField] private string cookState = "Cook";
        [Tooltip("Played when the chef hands food to a customer (see HomeCustomers).")]
        [SerializeField] private string giveState = "GiveItem";
        [SerializeField] private float giveDuration = 1.9f;
        [Tooltip("Seconds into the give animation when the food reaches the customer.")]
        [SerializeField] private float handOverTime = 0.9f;
        [SerializeField] private float chefWalkSpeed = 1.4f;
        [Tooltip("Smoke rising from the cooking. On only while the chef cooks.")]
        [SerializeField] private GameObject cookSmoke;
        [Tooltip("Where the smoke sits, in the chef spot's own space (so it follows the chef to each cart).")]
        [SerializeField] private Vector3 smokeOffset = new Vector3(0f, 0.95f, 0.22f);

        [Header("Reveal")]
        [Tooltip("Spawned where each prop lands, and where replaced props vanish.")]
        [SerializeField] private GameObject landVfx;
        [SerializeField] private float landVfxScale = 0.05f;
        [Tooltip("Played once over a piece when it has finished arriving.")]
        [SerializeField] private GameObject finishVfx;
        [SerializeField] private float finishVfxScale = 0.06f;
        [SerializeField] private float dropHeight = 0.8f;
        [SerializeField] private float dropDuration = 0.35f;
        [SerializeField] private float propStagger = 0.15f;
        [SerializeField] private float startDelay = 0.35f;

        [Header("UI confetti")]
        [Tooltip("Screen-space confetti shower played over the diorama view on Home when a stage " +
                 "finishes arriving, so it can't be missed. Spawned under the HomeDioramaView.")]
        [SerializeField] private GameObject uiConfetti;
        [SerializeField] private float uiConfettiLife = 4f;

        private readonly HashSet<string> _shown = new HashSet<string>();
        private bool _started;
        private bool _revealing;
        private bool _cooking;
        private int _serveToken;

        /// <summary>True while a bought piece is arriving; customers hold back meanwhile.</summary>
        public bool IsRevealing => _revealing;

        /// <summary>The chef is at a cart and free to serve a customer.</summary>
        public bool CanServe => _started && _cooking && !_revealing && chef != null && chef.isActiveAndEnabled;

        /// <summary>
        /// The chef hands food over the counter, then goes back to cooking. Returns the seconds
        /// until the food reaches the customer, or -1 if the chef can't serve right now.
        /// </summary>
        public float ServeCustomer()
        {
            if (!CanServe) return -1f;
            int token = ++_serveToken;
            chef.Play(giveState, 0, 0f);
            // A cheerful little bounce as the food goes over the counter.
            Transform t = chef.transform;
            t.DOKill(true);
            DOTween.Sequence().SetLink(t.gameObject)
                .AppendInterval(handOverTime * 0.6f)
                .Append(t.DOPunchScale(new Vector3(0.06f, 0.1f, 0.06f), 0.4f, 5, 0.6f))
                .Join(t.DOPunchRotation(new Vector3(0f, 0f, 6f), 0.5f, 5, 0.6f));
            StartCoroutine(BackToCooking(token));
            return handOverTime;
        }

        private IEnumerator BackToCooking(int token)
        {
            yield return new WaitForSeconds(giveDuration);
            // A reveal may have walked the chef somewhere since; it sets the state itself.
            if (token == _serveToken && CanServe) chef.Play(cookState, 0, 0f);
        }

        private bool Owns(string id) => gameSetting != null && gameSetting.HasDecor(id);

        private void OnEnable()
        {
            DecorCatalog.Changed += TryReveal;
            DecorPopup.Closed += TryReveal;
            // Pieces bought while the diorama was hidden arrive now.
            if (_started) TryReveal();
        }

        private void OnDisable()
        {
            DecorCatalog.Changed -= TryReveal;
            DecorPopup.Closed -= TryReveal;
            // A reveal cut short by Home closing finishes instantly instead of stopping halfway.
            if (_revealing) SnapAll();
            _revealing = false;
        }

        // Start rather than Awake: the save is loaded by then whichever order things woke in.
        private void Start()
        {
            SnapAll();
            _started = true;
        }

        /// <summary>Shows every owned piece in place, with no animation.</summary>
        private void SnapAll()
        {
            StopAllCoroutines();
            _shown.Clear();

            Transform cookSpot = null;
            foreach (var piece in pieces)
            {
                bool owned = Owns(piece.decorId);
                if (owned)
                {
                    _shown.Add(piece.decorId);
                    if (piece.chefSpot != null) cookSpot = piece.chefSpot;
                }
                SetRoots(piece.roots, owned);
            }
            // Second pass: an owned upgrade hides what it replaced, whatever the list order.
            foreach (var piece in pieces)
            {
                if (Owns(piece.decorId)) SetRoots(piece.replaces, false);
            }

            bool cooking = cookSpot != null;
            _cooking = cooking;
            PlaceChef(cooking ? cookSpot : chefIdleSpot, cooking ? cookState : idleState);
            SetSmoke(cooking ? cookSpot : null);
        }

        private static void SetRoots(GameObject[] roots, bool active)
        {
            if (roots == null) return;
            foreach (var root in roots)
            {
                if (root == null) continue;
                root.SetActive(active);
                foreach (Transform prop in root.transform)
                {
                    prop.DOKill(true);
                }
            }
        }

        private void SetSmoke(Transform spot)
        {
            if (cookSmoke == null) return;
            if (spot != null) cookSmoke.transform.position = spot.TransformPoint(smokeOffset);
            cookSmoke.SetActive(spot != null);
        }

        private void TryReveal()
        {
            if (!_started || _revealing || !isActiveAndEnabled || DecorPopup.IsOpen) return;

            foreach (var piece in pieces)
            {
                if (!_shown.Contains(piece.decorId) && Owns(piece.decorId))
                {
                    StartCoroutine(RevealPending());
                    return;
                }
            }
        }

        // Reveals every owned-but-hidden piece, in list order, one after another.
        private IEnumerator RevealPending()
        {
            _revealing = true;
            _serveToken++;
            yield return new WaitForSeconds(startDelay);

            foreach (var piece in pieces)
            {
                if (_shown.Contains(piece.decorId) || !Owns(piece.decorId)) continue;
                _shown.Add(piece.decorId);

                // An idle chef steps aside first, since the first cart lands where they stand.
                // A cooking chef waits for the new cart and then hops onto it - moving first
                // would leave them standing in the air where the new cart is about to be.
                bool moveFirst = piece.chefSpot != null && !_cooking;
                if (piece.chefSpot != null) SetSmoke(null);
                if (moveFirst) yield return ChefTo(piece.chefSpot);
                yield return Vanish(piece.replaces);
                yield return RevealPiece(piece);
                if (piece.chefSpot != null)
                {
                    if (!moveFirst) yield return ChefTo(piece.chefSpot);
                    _cooking = true;
                    SetSmoke(piece.chefSpot);
                }

                yield return new WaitForSeconds(0.2f);
            }

            _revealing = false;
            // Something else may have been bought meanwhile.
            TryReveal();
        }

        // Replaced props shrink away in a poof, all together.
        private IEnumerator Vanish(GameObject[] roots)
        {
            if (roots == null) yield break;

            var shrunk = new List<KeyValuePair<Transform, Vector3>>();
            foreach (var root in roots)
            {
                if (root == null || !root.activeSelf) continue;
                foreach (Transform prop in root.transform)
                {
                    if (!prop.gameObject.activeSelf || prop.GetComponent<ParticleSystem>() != null) continue;
                    Transform p = prop;
                    p.DOKill(true);
                    Vector3 scale = p.localScale;
                    shrunk.Add(new KeyValuePair<Transform, Vector3>(p, scale));
                    DOTween.Sequence().SetLink(p.gameObject)
                        .Append(p.DOScale(scale * 1.12f, 0.12f).SetEase(Ease.OutQuad))
                        .Append(p.DOScale(Vector3.zero, 0.25f).SetEase(Ease.InBack))
                        .AppendCallback(() => SpawnVfx(landVfx, p.position, landVfxScale * 1.6f));
                }
            }
            if (shrunk.Count == 0) yield break;

            if (SoundController.Instance != null) SoundController.Instance.PlayWhooshSoundClips();
            yield return new WaitForSeconds(0.4f);
            if (SoundController.Instance != null) SoundController.Instance.PlayBubbleSoundClips();
            SetRoots(roots, false);
            // Back to size while hidden, so a later Snap would show them whole.
            foreach (var pair in shrunk)
            {
                if (pair.Key != null) pair.Key.localScale = pair.Value;
            }
            yield return new WaitForSeconds(0.15f);
        }

        private IEnumerator RevealPiece(Piece piece)
        {
            var props = new List<Transform>();
            foreach (var root in piece.roots)
            {
                if (root == null) continue;
                root.SetActive(true);
                foreach (Transform prop in root.transform)
                {
                    // Effects living in a piece are not props to drop in.
                    if (prop.gameObject == cookSmoke || prop.GetComponent<ParticleSystem>() != null) continue;
                    if (!prop.gameObject.activeSelf) continue;
                    props.Add(prop);
                }
            }

            Vector3 centre = Vector3.zero;
            for (int i = 0; i < props.Count; i++)
            {
                Transform prop = props[i];
                centre += prop.position;
                Vector3 pos = prop.localPosition;
                Vector3 scale = prop.localScale;
                Vector3 up = prop.parent != null ? prop.parent.InverseTransformVector(Vector3.up * dropHeight) : Vector3.up * dropHeight;

                prop.DOKill(true);
                prop.localPosition = pos + up;
                prop.localScale = Vector3.zero;

                float delay = i * propStagger;
                Sequence seq = DOTween.Sequence().SetLink(prop.gameObject);
                seq.AppendInterval(delay);
                seq.AppendCallback(PlayWhoosh);
                seq.Append(prop.DOLocalMove(pos, dropDuration).SetEase(Ease.InQuad));
                seq.Join(prop.DOScale(scale, dropDuration * 0.8f).SetEase(Ease.OutBack));
                seq.AppendCallback(() => Landed(prop));
                // Squash on landing, then spring back.
                seq.Append(prop.DOScale(new Vector3(scale.x * 1.18f, scale.y * 0.78f, scale.z * 1.18f), 0.08f).SetEase(Ease.OutQuad));
                seq.Append(prop.DOScale(scale, 0.35f).SetEase(Ease.OutElastic));
            }

            float total = props.Count > 0 ? (props.Count - 1) * propStagger + dropDuration + 0.45f : 0f;
            yield return new WaitForSeconds(total);

            if (props.Count > 0)
            {
                SpawnVfx(finishVfx, centre / props.Count, finishVfxScale);
                SpawnUiConfetti();
                if (SoundController.Instance != null) SoundController.Instance.PlayDecorComplete();
            }
        }

        // Walks along the ground to below the spot, then hops up (or down) onto it.
        private IEnumerator ChefTo(Transform spot)
        {
            if (chef == null || spot == null) yield break;

            Transform t = chef.transform;
            Vector3 target = spot.position;
            Vector3 below = new Vector3(target.x, t.position.y, target.z);
            Vector3 flat = below - t.position;
            float distance = flat.magnitude;

            t.DOKill();
            Sequence seq = DOTween.Sequence().SetLink(t.gameObject);
            if (distance > 0.05f)
            {
                chef.Play(walkState, 0, 0f);
                seq.Append(t.DORotateQuaternion(Quaternion.LookRotation(flat), 0.25f));
                seq.Append(t.DOMove(below, distance / Mathf.Max(0.1f, chefWalkSpeed)).SetEase(Ease.InOutSine));
            }
            seq.Append(t.DORotateQuaternion(spot.rotation, 0.25f));
            if (Mathf.Abs(target.y - below.y) > 0.01f)
                seq.Append(t.DOJump(target, 0.35f, 1, 0.4f));
            yield return seq.WaitForCompletion();

            PlaceChef(spot, cookState);
            SpawnVfx(landVfx, target, landVfxScale);
            if (SoundController.Instance != null) SoundController.Instance.PlayBubbleSoundClips();
        }

        private void PlaceChef(Transform spot, string state)
        {
            if (chef == null) return;
            if (spot != null)
            {
                chef.transform.DOKill();
                chef.transform.SetPositionAndRotation(spot.position, spot.rotation);
            }
            if (chef.isActiveAndEnabled && !string.IsNullOrEmpty(state)) chef.Play(state, 0, 0f);
        }

        private void Landed(Transform prop)
        {
            SpawnVfx(landVfx, prop.position, landVfxScale);
            if (SoundController.Instance != null) SoundController.Instance.PlayDecorLand();
        }

        private HomeDioramaView _view;

        // Confetti showers down from the top of the diorama view, in the UI so it reads clearly.
        private void SpawnUiConfetti()
        {
            if (uiConfetti == null) return;
            if (_view == null) _view = FindFirstObjectByType<HomeDioramaView>();
            if (_view == null) return;

            var rect = (RectTransform)_view.transform;
            GameObject fx = Instantiate(uiConfetti, rect, false);
            fx.transform.position = rect.TransformPoint(new Vector3(rect.rect.center.x, rect.rect.yMax, 0f));
            // The confetti is authored in world units (its scaling ignores the canvas), so size it
            // to span the view however far the canvas sits from its camera.
            var first = fx.GetComponentInChildren<ParticleSystem>();
            float authoredWidth = first != null ? Mathf.Max(0.01f, first.shape.scale.x) : 4f;
            float viewWidth = rect.rect.width * rect.lossyScale.x;
            fx.transform.localScale = Vector3.one * (viewWidth * 1.05f / authoredWidth);
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true)) ps.Play(false);
            Destroy(fx, uiConfettiLife);
        }

        private static void PlayWhoosh()
        {
            if (SoundController.Instance != null) SoundController.Instance.PlayWhooshSoundClips();
        }

        // The diorama camera only sees its own layer, so the effect is put on it too.
        private void SpawnVfx(GameObject prefab, Vector3 position, float scale)
        {
            if (prefab == null) return;
            GameObject fx = Instantiate(prefab, position, prefab.transform.rotation, transform);
            fx.transform.localScale = prefab.transform.localScale * scale;
            foreach (var child in fx.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = gameObject.layer;

            float life = 2f;
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.loop = false;
                life = Mathf.Max(life, main.duration + main.startLifetime.constantMax);
            }
            Destroy(fx, life);
        }
    }
}
