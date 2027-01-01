using Strategy.Units;
using UnityEngine;

namespace Strategy.Presentation
{
    public sealed class CupolaTracer : MonoBehaviour
    {
        [SerializeField] private TankMachineGun _weapon;
        [SerializeField] private LineRenderer _line;
        private float _hideAt;

        private void OnEnable()
        {
            if (_weapon != null) _weapon.Fired += Flash;
        }

        private void OnDisable()
        {
            if (_weapon != null) _weapon.Fired -= Flash;
            if (_line != null) _line.enabled = false;
        }

        private void Flash(Vector3 impact)
        {
            var forward = (impact - transform.position).normalized;
            if (forward.sqrMagnitude > 0)
            {
                var fx = CombatFx.InScene();
                fx.Muzzle(transform.position, forward, ShotKind.Rifle, true, _weapon.transform);
                fx.Impact(impact, -forward, ShotKind.Rifle);
            }
            if (!CombatFx.CanShowTracer(_weapon.transform, transform.position, impact))
            {
                _line.enabled = false;
                return;
            }
            _line.SetPosition(0, transform.position);
            _line.SetPosition(1, impact);
            _line.enabled = true;
            _hideAt = Time.time + .045f;
        }

        private void Update()
        {
            if (_line.enabled && Time.time >= _hideAt) _line.enabled = false;
        }
    }
}
