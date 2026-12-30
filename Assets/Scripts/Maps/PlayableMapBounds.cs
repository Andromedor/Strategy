using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Strategy.Maps
{
    /// <summary>Єдині межі доступної області XZ, визначені червоною лінією поточної карти.</summary>
    public static class PlayableMapBounds
    {
        private static readonly List<GameObject> SceneRoots = new();
        private static Scene _cachedScene;
        private static LineRenderer _border;
        private static Bounds _bounds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _cachedScene = default;
            _border = null;
            SceneRoots.Clear();
        }

        public static bool TryGetBounds(out Bounds bounds)
        {
            Scene scene = SceneManager.GetActiveScene();

            if (!_cachedScene.Equals(scene))
            {
                _cachedScene = scene;
                _border = null;
            }

            if (!_border)
            {
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    bounds = default;
                    return false;
                }

                SceneRoots.Clear();
                scene.GetRootGameObjects(SceneRoots);
                foreach (GameObject root in SceneRoots)
                {
                    if (root.name != "MapBoundary")
                        continue;

                    Transform red = root.transform.Find("RedBorder");
                    if (red)
                        _border = red.GetComponent<LineRenderer>();
                    break;
                }
                SceneRoots.Clear();

                if (!_border || _border.positionCount < 4)
                {
                    _border = null;
                    bounds = default;
                    return false;
                }

                Vector3 WorldPosition(int index)
                {
                    Vector3 point = _border.GetPosition(index);
                    return _border.useWorldSpace ? point : _border.transform.TransformPoint(point);
                }

                _bounds = new Bounds(WorldPosition(0), Vector3.zero);
                for (int i = 1; i < _border.positionCount; i++)
                    _bounds.Encapsulate(WorldPosition(i));

                if (_bounds.size.x < 2f || _bounds.size.z < 2f)
                {
                    _border = null;
                    bounds = default;
                    return false;
                }
            }

            bounds = _bounds;
            return true;
        }

        public static bool ContainsXZ(Vector3 center, float halfWidth, float halfDepth)
        {
            // Тестові сцени без ігрової межі зберігають попередню поведінку.
            if (!TryGetBounds(out Bounds bounds))
                return true;

            const float tolerance = 0.0001f;
            return center.x - halfWidth >= bounds.min.x - tolerance &&
                   center.x + halfWidth <= bounds.max.x + tolerance &&
                   center.z - halfDepth >= bounds.min.z - tolerance &&
                   center.z + halfDepth <= bounds.max.z + tolerance;
        }
    }
}
