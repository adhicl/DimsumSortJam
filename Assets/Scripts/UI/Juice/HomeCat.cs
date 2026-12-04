using DG.Tweening;
using UnityEngine;

namespace UI.Juice
{
    /// <summary>
    /// Brings the diorama's cat to life on top of its tail-swish animation: it breathes, and
    /// every few seconds does something - looks around, hops, stretches, or swishes its tail
    /// faster. Works on the rig's root (<see cref="body"/>), which the animation itself never
    /// moves, so the two play together, and the decor reveal can still drop the cat in.
    /// </summary>
    public class HomeCat : MonoBehaviour
    {
        [Tooltip("The rig's root bone parent (Cat_Root). Breathing and actions move this.")]
        [SerializeField] private Transform body;
        [SerializeField] private Animator animator;

        [Header("Breathing")]
        [SerializeField] private float breathScale = 0.035f;
        [SerializeField] private float breathPeriod = 2.4f;

        [Header("Actions")]
        [Tooltip("Seconds between actions (random in this range).")]
        [SerializeField] private Vector2 actionEvery = new Vector2(3f, 7f);
        [SerializeField] private float lookDegrees = 35f;
        [SerializeField] private float hopHeight = 0.06f;

        private Vector3 _restPos;
        private Quaternion _restRot;
        private Vector3 _restScale;
        private float _nextAction;
        private float _phase;
        private int _upAxis = 1; // which of the rig's local axes points up in the cat's space

        // Offsets the actions tween; Update adds them to the rest pose with the breathing.
        private float _hop;
        private float _look;
        private Vector3 _squash = Vector3.zero;
        private Sequence _action;

        private void Reset()
        {
            body = transform.Find("Cat_Root");
            animator = GetComponent<Animator>();
        }

        private void OnEnable()
        {
            if (body == null) return;
            _restPos = body.localPosition;
            _restRot = body.localRotation;
            _restScale = body.localScale;
            // Rigs are often imported lying on their side (-90 X): find the axis that's vertical.
            Vector3 up = Quaternion.Inverse(_restRot) * Vector3.up;
            Vector3 a = new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z));
            _upAxis = a.x > a.y && a.x > a.z ? 0 : (a.y >= a.z ? 1 : 2);
            _phase = Random.value * 10f;
            _nextAction = Time.time + Random.Range(1.5f, actionEvery.y);
        }

        private void OnDisable()
        {
            _action?.Kill();
            if (animator != null) animator.speed = 1f;
            if (body == null) return;
            body.localPosition = _restPos;
            body.localRotation = _restRot;
            body.localScale = _restScale;
        }

        private void Update()
        {
            if (body == null) return;
            if (Time.time >= _nextAction && (_action == null || !_action.IsActive()))
            {
                DoSomething();
                _nextAction = Time.time + Random.Range(actionEvery.x, actionEvery.y);
            }

            float breath = Mathf.Sin((Time.time + _phase) * Mathf.PI * 2f / breathPeriod) * breathScale;
            body.localPosition = _restPos + Vector3.up * _hop;
            body.localRotation = Quaternion.Euler(0f, _look, 0f) * _restRot;
            // _squash.y is the vertical stretch, x/z the sideways bulge.
            float side = 1f - breath * 0.4f + _squash.x;
            Vector3 k = new Vector3(side, side, side);
            k[_upAxis] = 1f + breath + _squash.y;
            body.localScale = Vector3.Scale(_restScale, k);
        }

        private void DoSomething()
        {
            _action?.Kill();
            _action = DOTween.Sequence().SetLink(gameObject);
            switch (Random.Range(0, 4))
            {
                case 0: // Looks one way, then the other, then back.
                    float side = Random.value < 0.5f ? -1f : 1f;
                    _action.Append(DOTween.To(() => _look, v => _look = v, lookDegrees * side, 0.35f).SetEase(Ease.OutBack))
                        .AppendInterval(0.7f)
                        .Append(DOTween.To(() => _look, v => _look = v, -lookDegrees * side * 0.7f, 0.45f).SetEase(Ease.InOutSine))
                        .AppendInterval(0.5f)
                        .Append(DOTween.To(() => _look, v => _look = v, 0f, 0.35f).SetEase(Ease.OutQuad));
                    break;
                case 1: // A little hop on the spot, squashing on take-off and landing.
                    _action.Append(Squash(new Vector3(0.12f, -0.15f, 0.12f), 0.1f))
                        .Append(DOTween.To(() => _hop, v => _hop = v, hopHeight, 0.18f).SetEase(Ease.OutQuad))
                        .Join(Squash(new Vector3(-0.08f, 0.14f, -0.08f), 0.18f))
                        .Append(DOTween.To(() => _hop, v => _hop = v, 0f, 0.16f).SetEase(Ease.InQuad))
                        .Append(Squash(new Vector3(0.12f, -0.12f, 0.12f), 0.08f))
                        .Append(Squash(Vector3.zero, 0.3f).SetEase(Ease.OutElastic));
                    break;
                case 2: // A long, lazy stretch.
                    _action.Append(Squash(new Vector3(0.15f, -0.1f, 0.15f), 0.6f).SetEase(Ease.InOutSine))
                        .AppendInterval(0.4f)
                        .Append(Squash(Vector3.zero, 0.5f).SetEase(Ease.OutBack));
                    break;
                default: // An excited tail swish.
                    if (animator != null)
                    {
                        _action.AppendCallback(() => animator.speed = 2.6f)
                            .AppendInterval(1.4f)
                            .AppendCallback(() => animator.speed = 1f);
                    }
                    break;
            }
        }

        private Tween Squash(Vector3 to, float duration)
        {
            return DOTween.To(() => _squash, v => _squash = v, to, duration).SetEase(Ease.OutQuad);
        }
    }
}
