using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    /// <summary>
    /// Shows a 3D home diorama inside the UI. The view spawns a <see cref="HomeDiorama"/> prefab,
    /// whose own camera renders it into a RenderTexture, and this RawImage displays it, so the
    /// scene scrolls, fades and masks with the home page like any other UI element.
    ///
    /// Swap dioramas with <see cref="Show"/>; the old one is destroyed and the new one films into
    /// the same texture.
    ///
    /// The texture is sized to the pixels the RawImage covers on this screen, so the diorama is
    /// sharp on any device without paying for a fixed oversized texture. The diorama is active
    /// (and its camera renders) only while this object is enabled.
    ///
    /// In the editor the diorama is spawned as a preview that is never saved into the scene, so
    /// the Home scene only holds this view and a reference to the prefab.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(RawImage))]
    public class HomeDioramaView : MonoBehaviour
    {
        [Tooltip("The diorama shown until something calls Show with another one.")]
        [SerializeField] private HomeDiorama dioramaPrefab;

        [Tooltip("Optional: a diorama already placed in the scene, shown instead of spawning the prefab. " +
                 "Handy while arranging one - edit it in the scene, then apply the overrides to its prefab.")]
        [SerializeField] private HomeDiorama placedDiorama;

        [Tooltip("Longest edge of the RenderTexture, in pixels. Caps memory on very high-res screens.")]
        [SerializeField] private int maxResolution = 1440;

        [Tooltip("Render at this fraction of the on-screen size. Below 1 trades sharpness for speed.")]
        [Range(0.5f, 1f)]
        [SerializeField] private float renderScale = 1f;

        private RawImage _image;
        private RenderTexture _texture;
        private Canvas _canvas;
        private HomeDiorama _diorama;

        /// <summary>The diorama prefab currently shown.</summary>
        public HomeDiorama CurrentPrefab => dioramaPrefab;

        /// <summary>The diorama being shown (placed or spawned), or null while disabled or empty.</summary>
        public HomeDiorama CurrentInstance => placedDiorama != null ? placedDiorama : _diorama;

        /// <summary>Replaces the shown diorama with another prefab. Null clears it.</summary>
        public void Show(HomeDiorama prefab)
        {
            if (placedDiorama == null && prefab == dioramaPrefab && _diorama != null) return;

            // A placed diorama gives way to the requested prefab; it is hidden, not destroyed,
            // since it belongs to the scene.
            if (placedDiorama != null)
            {
                Camera placedCam = placedDiorama.DioramaCamera;
                if (placedCam != null) placedCam.targetTexture = null;
                if (Application.isPlaying) placedDiorama.gameObject.SetActive(false);
                placedDiorama = null;
            }

            dioramaPrefab = prefab;
            Despawn();
            if (isActiveAndEnabled) Spawn();
            Refresh();
        }

        private void OnEnable()
        {
            _image = GetComponent<RawImage>();
            _canvas = GetComponentInParent<Canvas>();

            if (placedDiorama != null)
            {
                if (Application.isPlaying) placedDiorama.gameObject.SetActive(true);
                if (placedDiorama.DioramaCamera != null) placedDiorama.DioramaCamera.enabled = true;
            }
            else if (_diorama == null) Spawn();
            else _diorama.gameObject.SetActive(true);
            Refresh();
        }

        private void OnDisable()
        {
            Camera cam = DioramaCamera;
            if (cam != null) cam.targetTexture = null;
            if (_image != null) _image.texture = null;
            Release();

            // At runtime keep it around (inactive) so reopening Home does not respawn it. In the
            // editor the instance would not survive a domain reload's lost reference, so drop it.
            // A placed diorama is left alone in the editor: it is part of the scene being edited.
            if (Application.isPlaying)
            {
                if (placedDiorama != null) placedDiorama.gameObject.SetActive(false);
                if (_diorama != null) _diorama.gameObject.SetActive(false);
            }
            else
            {
                Despawn();
            }
        }

        private void OnDestroy()
        {
            Despawn();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // Picking another prefab in the Inspector swaps the preview. Deferred, because
            // objects can't be created or destroyed inside OnValidate.
            if (Application.isPlaying) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null || !isActiveAndEnabled) return;
                if (placedDiorama != null)
                {
                    // The placed one is shown; a leftover preview would only double the scenery.
                    Despawn();
                    if (placedDiorama.DioramaCamera != null) placedDiorama.DioramaCamera.enabled = true;
                    Refresh();
                    return;
                }
                if (_diorama != null && _diorama.name == PreviewName(dioramaPrefab)) return;
                Despawn();
                Spawn();
                Refresh();
            };
        }
#endif

        private Camera DioramaCamera => CurrentInstance != null ? CurrentInstance.DioramaCamera : null;

        private void Spawn()
        {
            if (dioramaPrefab == null) return;

            // Unparented, at the prefab's own position: the diorama lives in world space far from
            // the UI and is only ever seen through its camera.
            _diorama = Instantiate(dioramaPrefab);
            _diorama.name = PreviewName(dioramaPrefab);
            if (!Application.isPlaying) SetHideFlagsRecursive(_diorama.transform, HideFlags.DontSave | HideFlags.NotEditable);
            if (_diorama.DioramaCamera != null) _diorama.DioramaCamera.enabled = true;
        }

        private void Despawn()
        {
            if (_diorama == null) return;
            if (Application.isPlaying) Destroy(_diorama.gameObject);
            else DestroyImmediate(_diorama.gameObject);
            _diorama = null;
        }

        private static string PreviewName(HomeDiorama prefab)
        {
            return prefab != null ? prefab.name + " (Home Diorama)" : string.Empty;
        }

        private static void SetHideFlagsRecursive(Transform t, HideFlags flags)
        {
            t.gameObject.hideFlags = flags;
            foreach (Transform child in t) SetHideFlagsRecursive(child, flags);
        }

        private void LateUpdate()
        {
            // Screen size and canvas scale can change at runtime (rotation, editor game view
            // resizes), so check every frame. It costs a few float compares when nothing changed.
            Refresh();
        }

        private void Refresh()
        {
            Camera dioramaCamera = DioramaCamera;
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
            Camera dioramaCamera = DioramaCamera;
            if (dioramaCamera != null && dioramaCamera.targetTexture == _texture) dioramaCamera.targetTexture = null;
            _texture.Release();
            if (Application.isPlaying) Destroy(_texture);
            else DestroyImmediate(_texture);
            _texture = null;
        }
    }
}
