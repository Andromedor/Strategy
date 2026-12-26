using Strategy.Buildings;
using Strategy.Core;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Presentation
{
    [DisallowMultipleComponent]
    public sealed class ResearchDomeMotion : MonoBehaviour
    {
        [SerializeField] private SupportCenter _center;
        [SerializeField] private TeamComponent _team;
        [SerializeField] private Transform _inner;
        [SerializeField] private Transform _outer;
        [SerializeField, Min(0)] private float _innerRpm = 3f;
        [SerializeField, Min(0)] private float _outerRpm = 2f;
        [SerializeField, Min(1)] private float _researchMultiplier = 5f;
        [SerializeField, Min(.01f)] private float _transitionSeconds = .9f;

        private float _drive;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            if (!_center.Ready(_team.Team))
            {
                _drive = 0;
                return;
            }

            // Стан спільний для команди. Після завантаження економіка замінює записи досліджень.
            var economy = ResourceManager.Instance;
            bool active = economy && economy.isActiveAndEnabled &&
                economy.ResearchStates.TryGetValue(_team.Team, out var research) && research.Pending >= 0;
            float next = Mathf.MoveTowards(_drive, active ? 1f : 0f, dt / _transitionSeconds);
            float speed = Mathf.SmoothStep(1f, _researchMultiplier, (_drive + next) * .5f);
            _drive = next;

            // Обертання навколо осі купола зберігає вихідний нахил дуг і фазу при зміні темпу.
            float degreesPerRpm = 6f * dt * speed;
            _inner.localRotation = Quaternion.AngleAxis(degreesPerRpm * _innerRpm, Vector3.up) * _inner.localRotation;
            _outer.localRotation = Quaternion.AngleAxis(-degreesPerRpm * _outerRpm, Vector3.up) * _outer.localRotation;
        }
    }
}
