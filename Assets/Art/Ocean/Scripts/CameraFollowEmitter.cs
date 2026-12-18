using UnityEngine;

namespace Cardumen.View
{
    /// <summary>
    /// Mantiene un emisor (p. ej. el Particle System del plancton, en espacio mundo) centrado en la
    /// cámara: las partículas nuevas aparecen alrededor del observador y las antiguas quedan quietas
    /// en el mundo, así que un único sistema cubre todo el océano.
    /// </summary>
    [ExecuteAlways]
    public sealed class CameraFollowEmitter : MonoBehaviour
    {
        [Tooltip("Cámara a seguir. Vacío = Camera.main.")]
        public Camera followCamera;
        [Tooltip("Altura máxima del centro del emisor (para no emitir sobre la superficie).")]
        public float maxHeight = 14f;

        void LateUpdate()
        {
            Camera cam = followCamera != null ? followCamera : Camera.main;
            if (cam == null)
                return;
            Vector3 p = cam.transform.position;
            p.y = Mathf.Min(p.y, maxHeight);
            transform.position = p;
        }
    }
}
