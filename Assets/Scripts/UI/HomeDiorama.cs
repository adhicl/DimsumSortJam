using UnityEngine;

namespace UI
{
    /// <summary>
    /// Root of one home-screen diorama prefab: the models, lights, volume and the camera that
    /// films them, all on the Diorama layer. <see cref="HomeDioramaView"/> spawns one of these and
    /// shows what its camera sees, so a new diorama is just a new prefab with this on its root.
    ///
    /// Only one diorama is spawned at a time, so every prefab can sit at the same spot and use
    /// the same layer without the cameras seeing each other's scenery.
    /// </summary>
    public class HomeDiorama : MonoBehaviour
    {
        [Tooltip("Renders this diorama, culling to the Diorama layer only. Its target texture is set by HomeDioramaView.")]
        [SerializeField] private Camera dioramaCamera;

        public Camera DioramaCamera => dioramaCamera;

        private void Reset()
        {
            dioramaCamera = GetComponentInChildren<Camera>(true);
        }
    }
}
