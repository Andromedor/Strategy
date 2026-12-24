using Strategy.Buildings;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Presentation
{
    [DisallowMultipleComponent]
    public sealed class ArmourDamage : MonoBehaviour
    {
        private static readonly int Damage = Shader.PropertyToID("_Damage");
        [SerializeField] private UnitCombat _unit;
        [SerializeField] private BuildingHealth _building;
        [SerializeField] private WreckMotion _frame;
        [SerializeField] private MeshRenderer[] _parts;
        private MaterialPropertyBlock _block;
        private float _previous = -1;

        private void OnEnable()
        {
            if (_unit != null)
            {
                _unit.HealthChanged += OnUnitHealth;
                OnUnitHealth(_unit);
            }
            if (_building != null)
            {
                _building.HealthChanged += OnBuildingHealth;
                OnBuildingHealth(_building);
            }
        }

        private void OnDisable()
        {
            if (_unit != null) _unit.HealthChanged -= OnUnitHealth;
            if (_building != null) _building.HealthChanged -= OnBuildingHealth;
        }

        private void OnUnitHealth(UnitCombat unit) => Apply(1 - unit.NormalizedHealth, unit.IsDead);

        private void OnBuildingHealth(BuildingHealth building)
        {
            // Недобудована частина споруди не є пошкодженням.
            float loss = (building.CurrentHealthLimit - building.CurrentHealth) / building.MaxHealth;
            Apply(loss, building.CurrentHealth <= 0);
        }

        private void Apply(float loss, bool destroyed)
        {
            if (_frame == null || _frame.IsFalling) return;
            float damage = destroyed ? 1 : Mathf.Round(Mathf.Clamp01(loss) * 32) / 32;
            if (damage == _previous && !destroyed) return;
            _previous = damage;
            _block ??= new MaterialPropertyBlock();
            foreach (MeshRenderer part in _parts)
            {
                part.GetPropertyBlock(_block);
                _block.SetFloat(Damage, damage);
                part.SetPropertyBlock(_block);
            }
            if (destroyed) _frame.Release(_parts);
        }
    }
}
