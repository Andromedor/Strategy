using UnityEngine;

namespace Strategy.Presentation
{
    internal struct InfantryTurnSteps
    {
        private Vector2 _footYaw;
        private float _previousYaw, _startYaw, _progress, _duration;
        private int _movingFoot;

        public float Lean { get; private set; }
        public float WeightShift { get; private set; }
        public float FootYaw(int index) => _footYaw[index];
        public float Lift(int index) => index == _movingFoot ? Mathf.Abs(WeightShift) : 0;

        public void Reset(float yaw)
        {
            this = default;
            _previousYaw = yaw;
            _movingFoot = -1;
        }

        public void Advance(float yaw, float stride, float dt, InfantryMotions motions)
        {
            float delta = Mathf.DeltaAngle(_previousYaw, yaw);
            _previousYaw = yaw;
            float speed = delta / dt;
            Lean = Mathf.Lerp(Lean, Mathf.Clamp(speed / 360f, -1, 1), 1 - Mathf.Exp(-14 * dt));
            WeightShift = 0;
            if (stride >= 1)
            {
                _movingFoot = -1;
                _footYaw = Vector2.zero;
                return;
            }

            // Компенсуємо обертання таза, щоб опорна стопа тримала напрям у світі.
            _footYaw -= Vector2.one * delta;
            if (_movingFoot < 0)
            {
                float left = Mathf.Abs(_footYaw.x);
                float right = Mathf.Abs(_footYaw.y);
                if (Mathf.Max(left, right) < motions.stepThreshold)
                    return;

                // Спочатку відкриваємо стійку в бік повороту, потім підтягуємо відсталу ногу.
                _movingFoot = Mathf.Approximately(left, right) ? (_footYaw.x < 0 ? 1 : 0) : (left > right ? 0 : 1);
                _startYaw = yaw + _footYaw[_movingFoot];
                _progress = 0;
                _duration = Mathf.Min(motions.turnStepDuration, 46f / Mathf.Max(1f, Mathf.Abs(speed)));
            }

            _progress = Mathf.Min(1, _progress + dt / Mathf.Max(.075f, _duration));
            float lag = Mathf.DeltaAngle(yaw, _startYaw);
            _footYaw[_movingFoot] = lag * (1 - Mathf.SmoothStep(0, 1, _progress));
            WeightShift = (_movingFoot == 0 ? 1 : -1) * motions.turnLift.Evaluate(_progress);
            if (_progress >= 1) _movingFoot = -1;
        }
    }
}
