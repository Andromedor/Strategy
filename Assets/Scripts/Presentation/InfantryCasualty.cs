using Strategy.Units;
using UnityEngine;

namespace Strategy.Presentation
{
    public sealed class InfantryCasualty : MonoBehaviour
    {
        [SerializeField] private UnitCombat _combat;
        [SerializeField] private InfantryMotions _motions;
        [SerializeField] private Transform _spray, _pool;
        [SerializeField] private Transform[] _limbs;
        [SerializeField] private MeshRenderer[] _clothing;
        [SerializeField, Range(0,1)] private float _severThreshold = .35f;
        [SerializeField] private float _lifetime = 12;
        private static readonly int Stain = Shader.PropertyToID("_Blood");
        private MaterialPropertyBlock _block;
        private float _time, _burst;
        private Transform _severed;
        private Vector3 _origin, _start, _impactDisplacement;
        private Quaternion _rotation, _joint;
        private bool _dead;

        internal void SetImpactDisplacement(Vector3 displacement) => _impactDisplacement = displacement;

        private void OnEnable()
        {
            _combat.Damaged += OnHit;
            _combat.HealthChanged += StainClothing;
            StainClothing(_combat);
        }

        private void OnDisable()
        {
            if (_combat == null) return;
            _combat.Damaged -= OnHit;
            _combat.HealthChanged -= StainClothing;
        }

        private void StainClothing(UnitCombat unit)
        {
            _block ??= new MaterialPropertyBlock();
            foreach (var piece in _clothing)
            {
                piece.GetPropertyBlock(_block);
                _block.SetFloat(Stain, 1 - unit.NormalizedHealth);
                piece.SetPropertyBlock(_block);
            }
        }

        private void OnHit(float damage)
        {
            _burst = .43f;
            _spray.gameObject.SetActive(true);
            _spray.localPosition = new Vector3(.03f,1.27f,.1f);
            _spray.localScale = Vector3.zero;
            if (!_combat.IsDead) return;
            _dead = true;
            transform.SetParent(null, true);
            _origin = transform.position;
            _rotation = transform.rotation;
            _pool.gameObject.SetActive(true);
            _pool.localScale = Vector3.zero;
            if (damage < _combat.MaxHealth * _severThreshold) return;
            _severed = _limbs[Mathf.Abs(GetEntityId().GetHashCode() / 2) % _limbs.Length];
            _start = _severed.position;
            _joint = _severed.rotation;
            _severed.SetParent(transform, true);
        }

        private void LateUpdate()
        {
            if (_burst > 0)
            {
                _burst -= Time.deltaTime;
                float t = 1 - Mathf.Max(0,_burst) / .43f;
                _spray.localScale = Vector3.one * t;
                _spray.localPosition = new Vector3(.03f,1.27f - 1.1f*t*t,.1f);
                if (_burst <= 0) _spray.gameObject.SetActive(false);
            }
            if (!_dead) return;
            _time += Time.deltaTime;
            float fall = _motions.collapse.Evaluate(Mathf.Min(1, _time / .83f));
            float sink = Mathf.Clamp01(_time + 1 - _lifetime);
            Vector3 displaced = _origin + _impactDisplacement * (1f - Mathf.Pow(1f - Mathf.Clamp01(_time / .28f), 2f));
            transform.SetPositionAndRotation(displaced + Vector3.up * (.16f * fall - sink),
                _rotation * Quaternion.Euler(-90 * fall, 0, 7 * Mathf.Sin(fall*Mathf.PI)));
            _pool.SetPositionAndRotation(displaced + _rotation * new Vector3(0,.018f-sink,-1.09f), _rotation);
            _pool.localScale = Vector3.one * Mathf.Min(1, _time * .6f);
            if (_severed != null)
            {
                float t = Mathf.Min(1,_time / .86f);
                Vector3 end = _origin + _rotation * new Vector3(1.05f,.09f-sink,-.68f);
                _severed.SetPositionAndRotation(Vector3.Lerp(_start,end,t) + Vector3.up * (2.2f*t*(1-t)),
                    Quaternion.Slerp(_joint,_rotation * Quaternion.Euler(90,28,0),t));
            }
            if (_time > _lifetime) Destroy(gameObject);
        }
    }
}
