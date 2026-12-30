using UnityEngine;
using Strategy.Units;
using Strategy.Data;
using Strategy.Buildings;

namespace Strategy.Presentation
{
    [DefaultExecutionOrder(-50)]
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
        private float _ready, _time, _pelvisYaw, _focus, _coverPose;
        private float _phase, _stride, _hit = 1, _fall = 1, _attack = 1, _duration;
        private int _side = 1;
        private int _visualSeed, _detail;
        private float _style, _weight, _run, _speed, _strideVelocity, _cycleLength = 1.38f;
        private float _woundPose, _pressurePose, _pickupTime = 1f, _switchPose, _lookYaw, _headPitch;
        private float _poseElapsed, _poseDelta, _breathPhase;
        private bool _forcePose;
        private InfantryVisualLod _meshLod;
        private InfantryFabricMotion _fabric;
        private readonly InfantryFootContact[] _contacts = new InfantryFootContact[2];

        private void Awake()
        {
            _visualSeed = GetEntityId().GetHashCode() & int.MaxValue;
            _time = (_visualSeed % 173) * .15f;
            _style = Mathf.Lerp(.92f, 1.08f, (_visualSeed % 101) / 100f);
            _weight = _combat.UnitData != null ? Mathf.InverseLerp(.1f, .4f, _combat.UnitData.PersonalArmour) : 0f;
            _groundMask = LayerMask.GetMask("Ground");
            _meshLod = GetComponent<InfantryVisualLod>();
            _fabric = new InfantryFabricMotion(_coat,_torso,_ties);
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
            _phase = (_visualSeed % 997) / 997f;
            _breathPhase = _phase * Mathf.PI * 2f;
            _stride = _speed = _run = _strideVelocity = 0f;
            _detail = 0;
            _poseDelta = 0f;
            _woundPose = _pressurePose = _switchPose = 0f;
            _ready = _focus = _coverPose = _lookYaw = _headPitch = 0f;
            _hit = _fall = _attack = _pickupTime = 1f;
            _poseElapsed = 0f;
            _forcePose = true;
            _contacts[0] = _contacts[1] = default;
            _travel = Vector3.forward;
            _fabric?.Reset(_breathPhase);
            _meshLod?.Apply(0);
            _gear.Hit += OnHit;
            _gear.Changed += ResetAttack;
            _gear.PickedUp += OnPickup;
            _combat.AttackStarted += OnAttack;
        }

        private float _low, _duck;
        private Quaternion _aimYaw, _aimPitch;
        private bool _posed;

        // Перед наведенням знімаємо лише нахил попередньої пози. Напрям пострілу
        // належить UnitCombat, а руки прив'язуються до оновлених хватів зброї.
        private void Update() => RestoreAim();

        private void RestoreAim()
        {
            if (!_posed) return;
            _torso.localRotation = _aimYaw;
            _gear.Pivot.localRotation = _aimPitch;
            _posed = false;
        }

        private void OnDisable()
        {
            RestoreAim();
            _low = _duck = 0;
            _gear.Hit -= OnHit;
            _gear.Changed -= ResetAttack;
            _gear.PickedUp -= OnPickup;
            _combat.AttackStarted -= OnAttack;
        }

        private void ResetAttack()
        {
            _attack = 1f;
            _forcePose = true;
        }

        private void OnPickup()
        {
            _pickupTime = 0f;
            _forcePose = true;
        }
        private void OnHit(bool fell)
        {
            _hit = 0;
            _forcePose = true;
            if (fell) _fall = 0;
        }

        private void OnAttack(UnitData data)
        {
            _attack = 0;
            _focus = .86f;
            _forcePose = true;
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
            // Реальна швидкість і напрям — лише вхідні дані візуалізації; корінь керується NavMesh.
            bool teleported = movement.magnitude > Mathf.Max(.45f, dt * 8f);
            if (teleported)
            {
                _stride = _speed = _run = _strideVelocity = 0f;
                _contacts[0] = _contacts[1] = default;
                _forcePose = true;
            }
            float step = teleported ? 0f : Mathf.Min(movement.magnitude, dt * 6f);
            float measured = step / dt;
            _speed = Mathf.Lerp(_speed, measured, 1f - Mathf.Exp(-12f * dt));
            if (measured > .08f)
            {
                Vector3 desired = transform.InverseTransformDirection(movement.normalized);
                float yaw = Mathf.Atan2(_travel.x, _travel.z) * Mathf.Rad2Deg;
                float targetYaw = Mathf.Atan2(desired.x, desired.z) * Mathf.Rad2Deg;
                _travel = Quaternion.Euler(0, Mathf.MoveTowardsAngle(yaw, targetYaw, dt * 720f), 0) * Vector3.forward;
            }
            _stride = Mathf.SmoothDamp(_stride, Mathf.Clamp01(_speed / 2.6f), ref _strideVelocity, .12f, 8f, dt);
            _run = Mathf.MoveTowards(_run, Mathf.InverseLerp(2.3f, 4.8f, _speed), dt * 4.5f);
            _cycleLength = Mathf.Lerp(.65f, 1.48f, _stride) * Mathf.Lerp(1f, 1.24f, _run) * _style * Mathf.Lerp(1f, 1.08f, _weight);
            _phase = Mathf.Repeat(_phase + step / Mathf.Max(.3f, _cycleLength), 1f);
            _hit = Mathf.Min(1, _hit + dt * 2.8f);
            _fall = Mathf.Min(1, _fall + dt / 1.3f);
            _attack = Mathf.Min(1, _attack + dt / Mathf.Max(.01f, _duration));
            _time += dt;
            _breathPhase = Mathf.Repeat(_breathPhase + dt * (2.8f + _run * 1.2f + _pressurePose * .7f) * _style, Mathf.PI*2f);
            _focus = Mathf.Max(0,_focus-dt);
            bool engaged = (_combat.IsAiming || _focus>0) && !(_gear.Held != null && _gear.Held.IsReloading);
            _ready = Mathf.MoveTowards(_ready, engaged ? 1f : 0f, dt * (engaged ? 7f : 3f));
            _woundPose = Mathf.MoveTowards(_woundPose, _gear.Wounded ? 1f : 0f, dt * 3f);
            _pressurePose = Mathf.MoveTowards(_pressurePose, Mathf.InverseLerp(.25f, 1f, _gear.Suppression), dt * 3.2f);
            _pickupTime = Mathf.MoveTowards(_pickupTime, 1f, dt / .55f);
            _switchPose = Mathf.MoveTowards(_switchPose, _gear.Switching ? 1f : 0f, dt * 9f);
            _low = Mathf.MoveTowards(_low, _gear.Low ? 1f : 0f, dt * (_gear.Low ? 3.4f : 2.3f));
            _duck = Mathf.MoveTowards(_duck, _gear.Posture == InfantryPosture.Crouching ? 1f : 0f, dt * 4f);
            UpdateLook(dt);
            float desiredCover = _gear.Cover switch { CoverGrade.Light => .11f, CoverGrade.Heavy => .23f, CoverGrade.Interior => .055f, _ => 0f };
            _coverPose = Mathf.MoveTowards(_coverPose, desiredCover, dt * .65f);
            float torsoYaw = Mathf.DeltaAngle(0,_torso.localEulerAngles.y);
            float follow = Mathf.MoveTowards(torsoYaw,0,Mathf.Lerp(12,34,_stride));
            _pelvisYaw = Mathf.MoveTowardsAngle(_pelvisYaw,follow,dt*410);
            _turn.Advance(transform.eulerAngles.y + _pelvisYaw, _stride, dt, _motions);
            int detail = _combat.Navigation != null && _combat.Navigation.enabled
                ? InfantryAnimationDetail.Level(transform.position) : 0;
            _poseElapsed += dt;
            bool changedDetail = detail != _detail;
            _detail = detail;
            _meshLod?.Apply(detail);
            bool completePose = _forcePose || changedDetail || (Time.frameCount + _visualSeed % 6) % (_detail + 1) == 0;
            if (completePose)
            {
                _poseDelta = Mathf.Min(.1f, _poseElapsed);
                _poseElapsed = 0f;
                _forcePose = false;
            }
            UpdateGroundOffset(_previous);
            // Ігрова точка пострілу є дочірньою корпусу. Корпус оновлюємо
            // однаково на кожному LOD, а частоту кінцівок та декору зменшуємо.
            ApplyPose(completePose);
        }

        private void UpdateLook(float dt)
        {
            float idle = Mathf.Sin(_time * .79f * _style) * 12f + Mathf.Sin(_time * .23f) * 5f;
            float desiredYaw = idle * (1f - _ready) * (1f - _pressurePose);
            float desiredPitch = 0f;
            if (_combat.IsAiming && _combat.AimTarget != null)
            {
                Vector3 local = _head.parent.InverseTransformDirection(_combat.AimTarget.position - _head.position);
                desiredYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -32f, 32f) * _ready;
                desiredPitch = Mathf.Clamp(-Mathf.Atan2(local.y, Mathf.Sqrt(local.x * local.x + local.z * local.z)) * Mathf.Rad2Deg, -18f, 18f) * _ready;
            }
            _lookYaw = Mathf.MoveTowards(_lookYaw, desiredYaw, dt * 95f);
            _headPitch = Mathf.MoveTowards(_headPitch, desiredPitch, dt * 65f);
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

        private void ApplyPose(bool complete = true)
        {
            float hurt = _motions.flinch.Evaluate(_hit);
            float crouch = _motions.stumble.Evaluate(_fall);
            float limp = _woundPose;
            float sway = Mathf.Sin(_phase * Mathf.PI * 2) * _stride;
            float pivot = (1 - _stride) * (1 - crouch);
            float shift = _turn.WeightShift * pivot;
            float lean = _turn.Lean * (1 - crouch);
            float breath = Mathf.Sin(_breathPhase);
            float pickup = Mathf.Max(0f, Mathf.Sin(Mathf.PI * _pickupTime));
            float pressure = _pressurePose * (1f - .55f * _stride) * (1f - crouch);
            var weapon = _gear.Held;
            bool melee = weapon != null && weapon.Profile.IsMelee;
            float guard = melee ? .42f + .58f * _ready : _ready;
            float lunge = melee ? Mathf.Sin(Mathf.PI*_attack) : 0;
            float bob = (Mathf.Lerp(.025f, .048f, _run) * Mathf.Cos(_phase * Mathf.PI * 4) - .048f) * _stride * (1f + _weight * .2f);
            var pelvis = Quaternion.Euler(0,_pelvisYaw,0);
            Vector3 offset = pelvis * new Vector3((.021f + .038f * limp) * sway + .046f * shift,
                _groundOffset + bob - .035f - .025f * Mathf.Abs(shift) - crouch * .36f -
                .043f * limp - guard*.057f - lunge*.036f - _coverPose - pressure*.16f - pickup*.13f,
                -.07f * hurt + lunge*.109f + _run*.045f + pickup*.035f);
            float prone = Mathf.SmoothStep(0, 1, _low);
            offset.y -= .12f * _duck;
            var facing = _torso.localRotation;
            var proneOffset = facing * new Vector3(sway * .04f, _groundOffset - .73f + .015f * Mathf.Abs(sway), -.25f);
            offset = Vector3.Lerp(offset, proneOffset, prone);
            if (prone > 0)
            {
                _aimYaw = facing;
                _aimPitch = _gear.Pivot.localRotation;
                _posed = true;
                _torso.localRotation = facing * Quaternion.Euler(68f * prone, 0, 0);
                _gear.Pivot.localRotation = Quaternion.Euler(-68f * prone, 0, 0) * _aimPitch;
            }
            _torso.localPosition = _rest + offset + Vector3.up * (.009f * breath * (1f + _run));
            if (!complete) return;
            _fabric?.Update(_poseDelta,_speed,_travel,_turn.Lean,_stride,_pressurePose);
            _coat.localPosition = _rest + offset;
            _coat.localRotation = pelvis * Quaternion.Euler(-6 * _stride - 6f * _run - 7f * pressure + 8f * pickup, 5 * sway - lean * 8, 4 * sway - 6 * shift);
            _head.localRotation = Quaternion.Euler(12 * limp + 21 * crouch - hurt * 19 + 2 * breath + _coverPose * 23f +
                pressure * 20f + pickup * 18f + _headPitch,
                sway * 4 + _lookYaw + (1f - _ready) * lean * 13f, hurt * 9 + _ready * 4 - lean * 5);
            _head.localRotation = Quaternion.Slerp(_head.localRotation, Quaternion.Euler(-61 + breath, _lookYaw, 4), prone);
            _coat.localRotation = Quaternion.Slerp(_coat.localRotation, facing * Quaternion.Euler(77, 0, sway * 6), prone);
            if (_ties != null) _ties.localRotation = Quaternion.Euler(15*_stride+hurt*19, 7*sway, 6*sway+breath*3);
            float reloadRemaining = weapon != null ? weapon.ReloadRemaining : 0f;
            float reload = reloadRemaining > 0f
                ? Mathf.Clamp01(1f - reloadRemaining / Mathf.Max(.01f, weapon.Profile.ReloadDuration)) : 0f;
            float reloadGesture = reloadRemaining > 0f ? Mathf.Sin(Mathf.PI * reload) : 0f;
            if (weapon != null) PoseWeapon(weapon, reloadGesture, pickup);
            for (int i = 0; i < 2; i++)
            {
                float phase = Mathf.Repeat(_phase + i * .5f, 1);
                float swing = _motions.stride.Evaluate(phase);
                float stride = _stride * (i == 0 ? 1 - limp * .57f : 1) * (1 - crouch);
                int side = i == 0 ? -1 : 1;
                _hips[i].localPosition = offset + pelvis * new Vector3(side * .098f, .944f, side * .026f);
                float lift = _motions.knee.Evaluate(phase) * stride * Mathf.Lerp(1f, .78f, _weight);
                float turnLift = _turn.Lift(i) * pivot;
                var planted = pelvis * Quaternion.Euler(0, _turn.FootYaw(i) * pivot, 0);
                Vector3 sole = planted * new Vector3(side * (.157f + .085f * guard - .055f * stride + .018f * _weight + .025f * pressure),
                    _groundOffset + .12f + lift*.179f + turnLift*_motions.turnStepHeight,
                    -side*(.067f + guard*.14f)*(1-stride) - (i==1?.35f:0)*crouch);
                float strideReach = _cycleLength * .25f * Mathf.Clamp01(stride * 3f);
                sole += _travel * (swing * strideReach);
                _contacts[i].Adjust(transform, ref sole, phase, stride, _detail, _groundOffset, _groundMask, _poseDelta);
                float toe = lift * (12 - 32 * swing);
                if (prone > 0)
                {
                    float push = .5f + .5f * side * sway;
                    var crawlHip = facing * new Vector3(side * .105f, _groundOffset + .20f, -.24f);
                    _hips[i].localPosition = Vector3.Lerp(_hips[i].localPosition, crawlHip, prone);
                    sole = Vector3.Lerp(sole, facing * new Vector3(side * (.21f + push * stride * .15f),
                        _groundOffset + .115f, -1.03f + push * stride * .36f), prone);
                    planted = Quaternion.Slerp(planted, facing * Quaternion.Euler(82f, 0, -side * 70f), prone);
                }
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
                    // Ліва рука виконує окремий декоративний жест, права зберігає хват.
                    float freeHand = i == 0 ? Mathf.Max(reloadGesture, pickup * .9f) : 0f;
                    Vector3 gesture = _torso.TransformPoint(new Vector3(-.23f, -.24f + .12f * reload, .29f));
                    if (pickup > reloadGesture) gesture = transform.TransformPoint(new Vector3(-.25f, .78f - .17f * pickup, .39f));
                    Vector3 handTarget = Vector3.Lerp(grip.position, gesture, freeHand);
                    HoldArm(_sleeves[i], _gloves[i], handTarget, side, freeHand > .001f);
                    _hands[i].rotation = Quaternion.Slerp(grip.rotation, _torso.rotation * Quaternion.Euler(28f, -17f, 12f), freeHand);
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

        private void PoseWeapon(InfantryWeapon weapon, float reloadGesture, float pickup)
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
                    pitch += 18f * reloadGesture;
                    yaw -= 12f * reloadGesture;
                    pos.y -= .07f * reloadGesture;
                    break;
            }
            float transition = Mathf.Max(_switchPose, pickup);
            pitch += transition * 24f + _pressurePose * 5f;
            pos.y -= transition * .10f;
            pos.z -= transition * .06f;
            pitch = Mathf.Lerp(pitch, pitch * .18f, _low);
            yaw *= 1f - _low;
            pos.y += _low * .055f;
            weapon.transform.SetLocalPositionAndRotation(pos, Quaternion.Euler(pitch,yaw,transition * 6f));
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
            => HoldArm(sleeve, glove, grip.position, side);

        private static void HoldArm(Transform sleeve, Transform glove, Vector3 target, int side, bool clampTarget = false)
        {
            Vector3 reach = target - sleeve.position;
            Vector3 direction = reach.sqrMagnitude > .0001f ? reach.normalized : sleeve.parent.forward;
            if (clampTarget) target = sleeve.position + direction * Mathf.Clamp(reach.magnitude, .06f, .624f);
            float distance = Mathf.Clamp(reach.magnitude, .06f, .624f);
            float along = (.302f * .302f - .323f * .323f + distance * distance) / (2 * distance);
            float lift = Mathf.Sqrt(Mathf.Max(0, .302f * .302f - along * along));
            Vector3 bend = Vector3.ProjectOnPlane(Vector3.down + sleeve.parent.right * (.47f * side), direction);
            Vector3 elbow = along * direction + lift * bend.normalized;
            sleeve.rotation = Quaternion.FromToRotation(Vector3.down, elbow);
            glove.rotation = Quaternion.FromToRotation(Vector3.down, target - glove.position);
        }
    }
}
