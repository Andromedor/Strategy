using UnityEngine;

namespace Strategy.Presentation
{
    // Один розрахунок камери на кадр. Частота візуальної пози не впливає на симуляцію.
    internal static class InfantryAnimationDetail
    {
        private static int _frame = -1;
        private static float _pixelsPerMetre;
        private static Vector3 _eye, _forward;
        private static bool _perspective;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _frame = -1;

        internal static int Level(Vector3 point)
        {
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                var camera = UnityEngine.Camera.main;
                _pixelsPerMetre = float.PositiveInfinity;
                _perspective = false;
                if (camera != null && camera.pixelHeight > 0)
                {
                    _pixelsPerMetre = .5f * camera.pixelHeight * Mathf.Abs(camera.projectionMatrix.m11);
                    _perspective = !camera.orthographic;
                    _eye = camera.transform.position;
                    _forward = camera.transform.forward;
                }
            }

            float depth = _perspective ? Vector3.Dot(point - _eye, _forward) : 1f;
            if (depth <= 0f) return 2;
            return LevelForPixels(1.8f * _pixelsPerMetre / Mathf.Max(.01f, depth));
        }

        internal static int LevelForPixels(float height) => height >= 72f ? 0 : height >= 36f ? 1 : 2;
    }
}