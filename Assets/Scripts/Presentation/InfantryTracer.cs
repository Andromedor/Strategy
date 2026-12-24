using Strategy.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace Strategy.Presentation
{
    internal sealed class InfantryTracer
    {
        private readonly MeshRenderer _shell;
        private readonly TrailRenderer _trail;
        private readonly Material _tracer, _original;
        private readonly float _width, _duration;
        private readonly ShadowCastingMode _shadows;
        private readonly bool _visible;

        public InfantryTracer(MeshRenderer shell, TrailRenderer trail)
        {
            _shell = shell;
            _trail = trail;
            _visible = shell.enabled;
            _original = trail.sharedMaterial;
            _width = trail.widthMultiplier;
            _duration = trail.time;
            _shadows = trail.shadowCastingMode;
            _tracer = Resources.Load<Material>("WeaponFX/Tracer");
        }

        // Пул спільний для стрілецької зброї та гармат. Розмір колайдера снаряда не змінюється.
        public void Apply(UnitData weapon)
        {
            bool infantry = weapon != null && weapon.IsInfantry;
            bool launcher = infantry && weapon.Weapon == InfantryArm.Launcher;
            _shell.enabled = !infantry && _visible;
            _trail.sharedMaterial = infantry ? _tracer : _original;
            _trail.shadowCastingMode = infantry ? ShadowCastingMode.Off : _shadows;
            _trail.widthMultiplier = infantry ? (launcher ? .32f : .14f) : _width;
            _trail.time = infantry ? (launcher ? .105f : .045f) : _duration;
        }
    }
}
