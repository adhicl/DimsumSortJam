using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// Shows the 3D home diorama inside the UI. A dedicated camera renders the diorama into a
    /// RenderTexture, and this RawImage displays it, so the scene scrolls, fades and masks with
    /// the home page like any other UI element.
    ///
    /// The texture is sized to the pixels the RawImage covers on this screen, so the diorama is
    /// sharp on any device without paying for a fixed oversized texture. The camera renders
    /// only while this object is enabled.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(RawImage))]
    public class HomeDioramaView : MonoBehaviour
    {
        [Tooltip("Camera that renders only the Diorama layer. It is enabled and disabled with this view.")]
        [SerializeField] private Camera dioramaCamera;

        [Tooltip("Longest edge of the RenderTexture, in pixels. Caps memory on very high-res screens.")]
        [SerializeField] private int maxResolution = 1440;

        [Tooltip("Render at this fraction of the on-screen size. Below 1 trades sharpness for speed.")]
        [Range(0.5f, 1f)]
        [SerializeField] private float renderScale = 1f;

        private RawImage _image;
        private RenderTexture _texture;
        private Canvas _canvas;

        private void OnEnable()
        {
            _image = GetComponent<RawImage>();
            _canvas = GetComponentInParent<Canvas>();
            if (dioramaCamera != null) dioramaCamera.enabled = true;
            Refresh();
        }

        private void OnDisable()
        {
            if (dioramaCamera != null)
            {
                dioramaCamera.enabled = false;
                dioramaCamera.targetTexture = null;
            }
            if (_image != null) _image.texture = null;
            Release();
        }

        private void LateUpdate()
        {
            // Screen size and canvas scale can change at runtime (rotation, editor game view
            // resizes), so check every frame. It costs a few float compares when nothing changed.
            Refresh();
        }

        private void Refresh()
        {
            if (dioramaCamera == null || _image == null) return;

            Vector2Int size = TargetSize();
            if (_texture == null || _texture.width != size.x || _texture.height != size.y)
            {
                Release();
                // ARGB32 keeps alpha so the page background shows around the diorama. The camera
                // renders HDR internally and post-processing writes alpha out (see the URP asset's
                // Alpha Processing setting).
                _texture = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32)
                {
                    name = "HomeDiorama RT",
                    hideFlags = HideFlags.DontSave,
                    useMipMap = false,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _texture.Create();
            }

            if (dioramaCamera.targetTexture != _texture) dioramaCamera.targetTexture = _texture;
            if (_image.texture != _texture) _image.texture = _texture;
        }

        private Vector2Int TargetSize()
        {
            Rect rect = ((RectTransform)transform).rect;
            float scale = _canvas != null ? _canvas.rootCanvas.scaleFactor : 1f;
            float w = Mathf.Max(16f, rect.width * scale * renderScale);
            float h = Mathf.Max(16f, rect.height * scale * renderScale);

            float longest = Mathf.Max(w, h);
            if (longest > maxResolution)
            {
                float shrink = maxResolution / longest;
                w *= shrink;
                h *= shrink;
            }
            return new Vector2Int(Mathf.RoundToInt(w), Mathf.RoundToInt(h));
        }

        private void Release()
        {
            if (_texture == null) return;
            if (dioramaCamera != null && dioramaCamera.targetTexture == _texture) dioramaCamera.targetTexture = null;
            _texture.Release();
            if (Application.isPlaying) Destroy(_texture);
            else DestroyImmediate(_texture);
            _texture = null;
        }
    }
}
