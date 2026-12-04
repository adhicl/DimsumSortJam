using UnityEngine;

namespace UI.Juice
{
    /// <summary>
    /// Sways an object gently around its pivot, as if in a breeze - for trees and other things
    /// rooted to the ground (the pivot should sit at the base). Two slow waves on different axes
    /// keep it from looking mechanical, and every so often a gust makes it lean a little further.
    /// Each object starts at a random point in the cycle, so neighbours never move in step.
    /// </summary>
    public class IdleSway : MonoBehaviour
    {
        [Tooltip("Degrees of lean side to side (local Z) and front to back (local X).")]
        [SerializeField] private Vector2 degrees = new Vector2(1.6f, 1.0f);
        [Tooltip("Seconds for one full sway.")]
        [SerializeField] private float period = 3.2f;
        [Tooltip("Seconds between gusts (random in this range). 0 turns gusts off.")]
        [SerializeField] private Vector2 gustEvery = new Vector2(5f, 10f);
        [Tooltip("How much further a gust leans it, as a multiple of the normal sway.")]
        [SerializeField] private float gustStrength = 2.2f;

        private Quaternion _rest;
        private float _phase;
        private float _gust;
        private float _nextGust;

        private void OnEnable()
        {
            _rest = transform.localRotation;
            _phase = Random.value * 100f;
            _nextGust = Time.time + Random.Range(gustEvery.x, gustEvery.y);
        }

        private void OnDisable()
        {
            transform.localRotation = _rest;
        }

        private void Update()
        {
            if (gustEvery.y > 0f && Time.time >= _nextGust)
            {
                _gust = 1f;
                _nextGust = Time.time + Random.Range(gustEvery.x, gustEvery.y);
            }
            _gust = Mathf.MoveTowards(_gust, 0f, Time.deltaTime * 0.6f);
            // Rises quickly and settles slowly: the lean eases in and out of each gust.
            float boost = 1f + (gustStrength - 1f) * Mathf.SmoothStep(0f, 1f, _gust);

            float t = (Time.time + _phase) * Mathf.PI * 2f / Mathf.Max(0.1f, period);
            float z = Mathf.Sin(t) * degrees.x * boost;
            float x = Mathf.Sin(t * 0.73f + 1.3f) * degrees.y * boost;
            // Leans in the parent's space, so a model imported on its side (-90 X) still sways
            // rather than twisting.
            transform.localRotation = Quaternion.Euler(x, 0f, z) * _rest;
        }
    }
}
