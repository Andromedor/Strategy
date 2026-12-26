using UnityEngine;
using Strategy.Units;
using Strategy.Data;

namespace Strategy.Presentation
{
    public sealed class RifleGait : MonoBehaviour
    {
        [SerializeField] private Transform _torso;
        [SerializeField] private Transform[] _hips;
        [SerializeField] private Transform[] _knees;
        [SerializeField] private Transform[] _sleeves;
        [SerializeField] private Transform[] _gloves;
        [SerializeField] private InfantryMotions _motions;
        [SerializeField] private InfantryLoadout _gear;
        [SerializeField] private UnitCombat _combat;
        [SerializeField] private Transform _coat, _head;
        [SerializeField] private Transform[] _hands, _feet;
        [SerializeField] private Transform _ties;
        [SerializeField] private Vector3 _rest = new(0,.986f,0);
        private Vector3 _previous;
        private Vector3 _travel = Vector3.forward;
        private InfantryTurnSteps _turn;
        private int _groundMask;
        private Vector3 _groundSample;
        private float _groundOffset;
        private float _ready, _time, _pelvisYaw, _focus;
        private float _phase, _stride, _hit = 1, _fall = 1, _attack = 1, _duration;
        private int _side = 1;

        private void Awake()
        {
            _time = Mathf.Abs(GetEntityId().GetHashCode() % 173) * .15f;
            _groundMask = LayerMask.GetMask("Ground");
        }

#if UNITY_EDITOR
        public void PoseForPreview(float ready)
        {
            _ready = ready;
            ApplyPose();
        }
#endif
        private void OnEnable()
        {
            _previous = transform.position;
            _turn.Reset(transform.eulerAngles.y + _pelvisYaw);
            _groundSample = Vector3.positiveInfinity;
            _stride = 0;
            _travel = Vector3.forward;
            _gear.Hit += OnHit;
            _gear.Changed += ResetAttack;
            _combat.AttackStarted += OnAttack;
        }

        private void OnDisable()
        {
            _gear.Hit -= OnHit;
            _gear.Changed -= ResetAttack;
            _combat.AttackStarted -= OnAttack;
        }

        private void ResetAttack() => _attack = 1;
        private void OnHit(bool fell)
        {
            _hit = 0;
            if (fell) _fall = 0;
        }

        private void OnAttack(UnitData data)
        {
            _attack = 0;
            _focus = .86f;
            if (!data.IsMelee) _ready = 1;
            _side *= -1;
            _duration = data.IsMelee ? data.ImpactDelay * 2 : Mathf.Min(.5f,data.AttackDelay);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || _combat.IsDead) return;
            Vector3 movement = transform.position - _previous;
            movement.y = 0;
            _previous = transform.position;
            UpdateGroundOffset(_previous);
            float step = Mathf.Min(movement.magnitude, dt * 6);
            if (step > dt * .05f)
                _travel = transform.InverseTransformDirection(movement.normalized);
            _phase = Mathf.Repeat(_phase + step / Mathf.Lerp(1.38f, 2.12f, step / (dt * 6f)), 1);
            _stride = Mathf.MoveTowards(_stride, Mathf.Clamp01(step / (dt * 2.6f)), dt * 9);
            _hit = Mathf.Min(1, _hit + dt * 2.8f);
            _fall = Mathf.Min(1, _fall + dt / 1.3f);
            _attack = Mathf.Min(1, _attack + dt / Mathf.Max(.01f, _duration));
            _time += dt;
            _focus = Mathf.Max(0,_focus-dt);
            bool engaged = (_combat.IsAiming || _focus>0) && !(_gear.Held != null && _gear.Held.IsReloading);
            _ready = Mathf.MoveTowards(_ready, engaged?1:0, dt*(engaged?6:2));
            float torsoYaw = Mathf.DeltaAngle(0,_torso.localEulerAngles.y);
            float follow = Mathf.MoveTowards(torsoYaw,0,Mathf.Lerp(12,34,_stride));
            _pelvisYaw = Mathf.MoveTowardsAngle(_pelvisYaw,follow,dt*410);
            _turn.Advance(transform.eulerAngles.y + _pelvisYaw, _stride, dt, _motions);
            ApplyPose();
        }

        // Запечена поверхня може проходити трохи вище за землю. Зміщуємо тільки позу,
        // а висоту для нерухомого бійця не перевіряємо заново щокадру.
        private void UpdateGroundOffset(Vector3 position)
        {
            if ((position - _groundSample).sqrMagnitude < .25f && Mathf.Abs(position.y - _groundSample.y) < .02f)
                return;

            _groundSample = position;
            _groundOffset = Physics.Raycast(position + Vector3.up * .25f, Vector3.down, out RaycastHit hit,
                .5f, _groundMask, QueryTriggerInteraction.Ignore) ? transform.InverseTransformPoint(hit.point).y : 0;
        }

        private void ApplyPose()
        {
            float hurt = _motions.flinch.Evaluate(_hit);
            float crouch = _motions.stumble.Evaluate(_fall);
            float limp = _gear.Wounded ? 1 : 0;
            float sway = Mathf.Sin(_phase * Mathf.PI * 2) * _stride;
            float pivot = (1 - _stride) * (1 - crouch);
            float shift = _turn.WeightShift * pivot;
            float lean = _turn.Lean * (1 - crouch);
            float breath = Mathf.Sin(_time*2.8f);
            var weapon = _gear.Held;
            bool melee = weapon != null && weapon.Profile.IsMelee;
            float guard = melee ? .42f + .58f * _ready : _ready;
            float lunge = melee ? Mathf.Sin(Mathf.PI*_attack) : 0;
            float bob = (.028f * Mathf.Cos(_phase*Mathf.PI*4) - .048f) * _stride;
            var pelvis = Quaternion.Euler(0,_pelvisYaw,0);
            Vector3 offset = pelvis * new Vector3((.021f + .038f * limp) * sway + .046f * shift,
                _groundOffset + bob - .035f - .025f * Mathf.Abs(shift) - crouch * .36f -
                .043f * limp - guard*.057f - lunge*.036f, -.07f * hurt + lunge*.109f);
            _torso.localPosition = _rest + offset + Vector3.up*(.007f*breath);
            _coat.localPosition = _rest + offset;
            _coat.localRotation = pelvis * Quaternion.Euler(-6 * _stride, 5 * sway - lean * 8, 4 * sway - 6 * shift);
            _head.localRotation = Quaternion.Euler(12 * limp + 21 * crouch - hurt * 19 + 2*breath,
                sway*4 + (1-_ready)*(9*Mathf.Sin(_time*.79f) + lean*13), hurt*9 + _ready*4 - lean*5);
            if (_ties != null) _ties.localRotation = Quaternion.Euler(15*_stride+hurt*19, 7*sway, 6*sway+breath*3);
            if (weapon != null) PoseWeapon(weapon);
            for (int i = 0; i < 2; i++)
            {
                float phase = Mathf.Repeat(_phase + i * .5f, 1);
                float swing = _motions.stride.Evaluate(phase);
                float stride = _stride * (i == 0 ? 1 - limp * .57f : 1) * (1 - crouch);
                int side = i == 0 ? -1 : 1;
                _hips[i].localPosition = offset + pelvis * new Vector3(side * .098f, .944f, side * .026f);
                float lift = _motions.knee.Evaluate(phase) * stride;
                float turnLift = _turn.Lift(i) * pivot;
                var planted = pelvis * Quaternion.Euler(0, _turn.FootYaw(i) * pivot, 0);
                Vector3 sole = planted * new Vector3(side * (.157f+.085f*guard-.055f*stride),
                    _groundOffset + .12f + lift*.179f + turnLift*_motions.turnStepHeight,
                    -side*(.067f + guard*.14f)*(1-stride) - (i==1?.35f:0)*crouch);
                sole += _travel * (swing * stride * .36f);
                float toe = lift * (12 - 32 * swing);
                SolveLeg(_hips[i],_knees[i],_feet[i],transform.TransformPoint(sole),transform.rotation*planted,
                    side*(9+7*guard),toe + turnLift*14 + (i==1?38:0)*crouch);
                if (i == 0 && _combat && _combat.Squad != null && _combat.Squad.Zone && _combat.Squad.Zone.Raising == _combat)
                {
                    float pull = Mathf.Sin(_time * 5f);
                    _sleeves[i].localRotation = Quaternion.Euler(-104 - 42 * pull, 0, -14);
                    _gloves[i].localRotation = Quaternion.Euler(-40 + 22 * pull, 0, 0);
                    _hands[i].localRotation = Quaternion.Euler(0, 30, 0);
                }
                else if (weapon != null)
                {
                    var grip = i == 0 ? weapon.LeftGrip : weapon.RightGrip;
                    HoldRifle(_sleeves[i], _gloves[i], grip, side);
                    _hands[i].rotation = grip.rotation;
                }
                else
                {
                    _sleeves[i].localRotation = Quaternion.Euler(15 - swing * stride * 28,0,side * (13+hurt*22));
                    _gloves[i].localRotation = Quaternion.Euler(-42 - crouch*26,0,0);
                    _hands[i].localRotation = Quaternion.identity;
                }
            }
        }

        // Стегно і гомілка згинаються навколо цільової точки стопи. Підошва не успадковує нахил гомілки.
        private static void SolveLeg(Transform hip, Transform knee, Transform foot, Vector3 ankle,
            Quaternion facing, float spread, float toe)
        {
            Vector3 direction = ankle - hip.position;
            float distance = Mathf.Clamp(direction.magnitude,.12f,.8239f);
            float along = (.444f*.444f - .38f*.38f + distance*distance)/(2*distance);
            Vector3 forward = facing * Quaternion.Euler(0,spread,0) * Vector3.forward;
            var bend = Vector3.ProjectOnPlane(forward,direction).normalized;
            Vector3 thigh = direction.normalized*along + bend*Mathf.Sqrt(Mathf.Max(0,.444f*.444f-along*along));
            hip.rotation = Quaternion.FromToRotation(Vector3.down,thigh) * facing;
            knee.rotation = Quaternion.FromToRotation(Vector3.down,ankle-knee.position) * facing;
            foot.rotation = facing * Quaternion.Euler(toe,spread,0);
        }

        private void PoseWeapon(InfantryWeapon weapon)
        {
            Vector3 pos = weapon.Mount;
            float pitch = 0, yaw = 0;
            float rest = (1 - _ready) * (1 - _stride*.54f);
            float carry = rest * (.95f + .05f * Mathf.Sin(_time * 1.61f));
            switch (weapon.Profile.Weapon)
            {
                case InfantryArm.Sabre:
                    yaw = _motions.slashYaw.Evaluate(_attack) + rest*16;
                    pitch = _motions.slashPitch.Evaluate(_attack) + (_side < 0 ? -32 * Mathf.Sin(_attack*Mathf.PI*2) : 0) + rest*9;
                    pos.z += .14f * Mathf.Sin(_attack * Mathf.PI);
                    break;
                case InfantryArm.Glaive:
                    float thrust = _motions.thrust.Evaluate(_attack);
                    pos.z += thrust;
                    pos.y -= rest*.083f;
                    pitch = -14 + thrust * 58 - 22 * rest;
                    yaw = 19 - thrust * 79;
                    break;
                default:
                    pitch = -_motions.brace.Evaluate(_attack) * (weapon.Profile.Weapon == InfantryArm.Launcher ? 9 : 3);
                    bool tube = weapon.Profile.Weapon == InfantryArm.Launcher;
                    pitch += carry*(tube?8:23);
                    yaw = -carry*(tube?6:34);
                    float swing = Mathf.Sin(_phase * Mathf.PI * 2) * _stride * (1 - _ready);
                    yaw += swing * 5;
                    pitch += Mathf.Abs(swing) * 3;
                    pos.z += swing * .027f;
                    pos.y -= carry*(tube?.025f:.095f);
                    pos.z += carry*.05f;
                    if (weapon.IsReloading)
                    {
                        float progress = 1f - Mathf.Clamp01(weapon.ReloadRemaining / weapon.Profile.ReloadDuration);
                        float gesture = Mathf.Sin(progress * Mathf.PI);
                        pitch += 18f * gesture;
                        yaw -= 12f * gesture;
                        pos.y -= .07f * gesture;
                    }
                    break;
            }
            weapon.transform.SetLocalPositionAndRotation(pos,Quaternion.Euler(pitch,yaw,0));
            // Спершу повертаємо до доступної зони обидва хвати, потім розраховуємо лікті.
            ClampReach(weapon.transform,weapon.LeftGrip,_sleeves[0]);
            ClampReach(weapon.transform,weapon.RightGrip,_sleeves[1]);
        }

        private static void ClampReach(Transform weapon, Transform grip, Transform shoulder)
        {
            Vector3 reach = grip.position - shoulder.position;
            if (reach.sqrMagnitude > .614f*.614f)
                weapon.position += Vector3.ClampMagnitude(reach,.614f) - reach;
        }

        // Перетин двох сфер задає лікоть, напрям згину зберігає природну позу під час віддачі.
        public static void HoldRifle(Transform sleeve, Transform glove, Transform grip, int side)
        {
            Vector3 reach = grip.position - sleeve.position;
            Vector3 direction = reach.normalized;
            float distance = Mathf.Clamp(reach.magnitude, .06f, .624f);
            float along = (.302f * .302f - .323f * .323f + distance * distance) / (2 * distance);
            float lift = Mathf.Sqrt(Mathf.Max(0, .302f * .302f - along * along));
            Vector3 bend = Vector3.ProjectOnPlane(Vector3.down + sleeve.parent.right * (.47f * side), direction);
            Vector3 elbow = along * direction + lift * bend.normalized;
            sleeve.rotation = Quaternion.FromToRotation(Vector3.down, elbow);
            glove.rotation = Quaternion.FromToRotation(Vector3.down, grip.position - glove.position);
        }
    }
}
