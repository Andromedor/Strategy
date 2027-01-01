using System;
using Strategy.Core;
using Strategy.Data;
using Strategy.Maps;
using Strategy.Presentation;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Buildings
{
    // Компонент виключно ігрової споруди RTS, зі спільним ігровим циклом.
    [DisallowMultipleComponent]
    public sealed class DefenseEmplacement : MonoBehaviour, ISimulationTickable
    {
        [SerializeField] private DefenseProfile _profile;
        [SerializeField] private Transform _visualPivot, _effectPoint;
        [SerializeField] private LineRenderer _streak;
        private static Collider[] _nearby=new Collider[64];
        private BuildingHealth _health;
        private BuildingConstructionState _construction;
        private TeamComponent _team;
        private float _readyAt, _streakUntil;
        private int _mask, _obstacles;
        private Transform _manualTarget;
        private bool _hasManualPoint, _replicatedManualTarget;
        private Vector3 _manualPoint;
        public Transform ManualTarget => _manualTarget;
        public bool HasManualTarget => _manualTarget || _replicatedManualTarget;
        internal void ApplyNetworkManualOrder(bool hasTarget, bool hasPoint, Vector3 point)
        {
            _replicatedManualTarget = hasTarget;
            _hasManualPoint = hasPoint;
            _manualPoint = point;
        }
        public bool HasManualPoint => _hasManualPoint;
        public Vector3 ManualPoint => _manualPoint;
        public TeamType Team => _team ? _team.Team : TeamType.Neutral;
        public DefenseProfile Profile=>_profile;
        public float CooldownRemaining=>Mathf.Max(0f,_readyAt-Time.time);
        public bool Ready=>isActiveAndEnabled && _profile && _health && !_health.IsDead && _team && _team.Team!=TeamType.Neutral &&
            (!_construction || !_construction.IsUnderConstruction);
        private void Awake()
        {
            _health=GetComponent<BuildingHealth>();
            _construction=GetComponent<BuildingConstructionState>();
            _team=GetComponent<TeamComponent>();
            _mask=LayerMask.GetMask("PlayerUnit","EnemyUnit","Building");
            _obstacles=LayerMask.GetMask("Obstacle");
            if(_streak) _streak.enabled=false;
        }
        private void OnEnable()=>GameTickRunner.Register(this,.2f,Mathf.Abs(GetEntityId().GetHashCode()%7)*.025f);
        private void OnDisable()
        {
            GameTickRunner.Unregister(this);
            if(_streak) _streak.enabled=false;
        }
        public void RestoreCooldown(float seconds)=>_readyAt=Time.time+Mathf.Max(0f,seconds);

        public bool CanOrderTarget(Transform target) => Ready && ResolveTarget(target);
        public bool CanOrderPoint(Vector3 point) => Ready && _profile.Role == DefenseRole.Area &&
            !float.IsNaN(point.x) && !float.IsInfinity(point.x) &&
            !float.IsNaN(point.y) && !float.IsInfinity(point.y) &&
            !float.IsNaN(point.z) && !float.IsInfinity(point.z) &&
            PlayableMapBounds.ContainsXZ(point, 0, 0) &&
            (point - transform.position).sqrMagnitude <= _profile.Range * _profile.Range &&
            FogOfWar.CanSee(Team, point);

        public bool OrderTarget(Transform target)
        {
            if (!Ready) return false;
            var resolved = ResolveTarget(target);
            if (!resolved) return false;
            _manualTarget = resolved;
            _hasManualPoint = false;
            return true;
        }

        public bool OrderPoint(Vector3 point)
        {
            if (!CanOrderPoint(point)) return false;
            _manualTarget = null;
            _manualPoint = point;
            _hasManualPoint = true;
            return true;
        }

        public bool ClearManualOrder()
        {
            bool changed = _manualTarget || _hasManualPoint;
            _manualTarget = null;
            _hasManualPoint = false;
            return changed;
        }

        // Ручний наказ використовує ті самі правила допустимості, що й автоматичний вибір.
        private Transform ResolveTarget(Transform target)
        {
            if (!target || !target.gameObject.activeInHierarchy || target.GetComponentInParent<Outpost>()) return null;
            var unit = target.GetComponentInParent<UnitCombat>();
            var building = target.GetComponentInParent<BuildingHealth>();
            if (unit && unit.IsDead || !unit && (!building || building.IsDead)) return null;
            var candidate = unit ? unit.transform : building.transform;
            var team = candidate.GetComponentInParent<TeamComponent>();
            if (!team || !TeamRelations.AreHostile(Team, team.Team) ||
                !FogOfWar.CanSee(Team, candidate.position) ||
                (candidate.position-transform.position).sqrMagnitude > _profile.Range*_profile.Range) return null;
            if (_profile.Role != DefenseRole.Area && Physics.Linecast(transform.position+Vector3.up*1.65f,
                candidate.position+Vector3.up*.75f,_obstacles,QueryTriggerInteraction.Ignore)) return null;
            return candidate;
        }
        public void Tick(GameTickContext context)
        {
            if(!Ready || !_effectPoint || !_visualPivot)return;
            if (_hasManualPoint && !CanOrderPoint(_manualPoint)) ClearManualOrder();
            if (_manualTarget && !ResolveTarget(_manualTarget)) ClearManualOrder();
            if(Time.time<_readyAt)return;
            if (_hasManualPoint)
            {
                _readyAt=Time.time+_profile.Interval;
                PlayGameAttack(null, _manualPoint);
                return;
            }
            var target = _manualTarget;
            if (!target)
            {
                _manualTarget = null;
                target=ChooseTarget();
            }
            if(!target)return;
            _readyAt=Time.time+_profile.Interval;
            PlayGameAttack(target, target.position);
        }

        private Transform ChooseTarget()
        {
            int count;
            while(true)
            {
                count=Physics.OverlapSphereNonAlloc(transform.position,_profile.Range,_nearby,_mask,QueryTriggerInteraction.Collide);
                if(count<_nearby.Length)break;
                Array.Resize(ref _nearby,_nearby.Length*2);
            }
            Transform best=null;float bestScore=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                var hit=_nearby[i];_nearby[i]=null;
                if(!hit)continue;
                var unit=hit.GetComponentInParent<UnitCombat>();
                var building=hit.GetComponentInParent<BuildingHealth>();
                if(unit && unit.IsDead || !unit && (!building || building.IsDead))continue;
                var team=hit.GetComponentInParent<TeamComponent>();
                if(!team || !TeamRelations.AreHostile(_team.Team,team.Team))continue;
                Transform candidate=unit ? unit.transform : building.transform;
                if(!FogOfWar.CanSee(_team.Team,candidate.position))continue;
                float distance=(candidate.position-transform.position).sqrMagnitude;
                if(distance>_profile.Range*_profile.Range)continue;
                bool infantry=unit && unit.UnitData && unit.UnitData.IsInfantry;
                float preference=_profile.Role==DefenseRole.Infantry ? infantry ? 1f:4f :
                    _profile.Role==DefenseRole.Armour ? unit&&!infantry ? 1f:3f : 1f;
                float score=distance*preference;
                if(score>=bestScore)continue;
                if(_profile.Role!=DefenseRole.Area && Physics.Linecast(transform.position+Vector3.up*1.65f,
                    candidate.position+Vector3.up*.75f,_obstacles,QueryTriggerInteraction.Ignore))continue;
                best=candidate;bestScore=score;
            }
            return best;
        }

        private void PlayGameAttack(Transform target, Vector3 impactPoint)
        {
            var unit=target ? target.GetComponent<UnitCombat>() : null;
            var building=target ? target.GetComponent<BuildingHealth>() : null;
            if(!unit&&!building&&_profile.Role!=DefenseRole.Area)return;
            Vector3 point=impactPoint+Vector3.up*.75f;
            Vector3 planar=Vector3.ProjectOnPlane(point-_visualPivot.position,Vector3.up);
            if(planar.sqrMagnitude>.001f)_visualPivot.rotation=Quaternion.LookRotation(planar);
            var fx=CombatFx.InScene();
            var kind=_profile.Role==DefenseRole.Infantry?ShotKind.Rifle:_profile.Role==DefenseRole.Armour?ShotKind.Tank:ShotKind.Artillery;
            fx.Muzzle(_effectPoint.position,_effectPoint.forward,kind,_profile.Role==DefenseRole.Infantry,transform);
            if(_profile.Role==DefenseRole.Area)
            {
                // Повторно використовуємо аркадний ігровий снаряд та ефект площі Strategy.
                var projectile=ArtilleryProjectile.Create(_effectPoint.position);
                projectile.Initialize(_effectPoint.position,impactPoint,4f,.85f,gameObject,_team,target,building!=null,
                    _profile.Damage,_profile.Area,1f,1f,.5f,.9f);
                return;
            }
            bool infantry=unit && unit.UnitData && unit.UnitData.IsInfantry;
            float damage=_profile.Damage;
            if(unit)
            {
                if(_profile.Role==DefenseRole.Infantry)
                {
                    if(infantry)unit.TakeCoverShot(damage,UnityEngine.Random.value);
                    else unit.TakeDamage(damage*.15f);
                }
                else
                {
                    if(infantry)unit.TakeBlastDamage(damage*.2f);
                    else unit.TakeDamage(damage);
                }
            }
            else building.TakeDamage(damage*(_profile.Role==DefenseRole.Infantry?.12f:.65f));
            if(_streak && CombatFx.CanShowTracer(transform,_effectPoint.position,point))
            {
                _streak.SetPosition(0,_effectPoint.position);
                _streak.SetPosition(1,point);
                _streak.enabled=true;
                _streakUntil=Time.time+.065f;
            }
            fx.Impact(point,Vector3.up,kind);
        }
        private void Update(){if(_streak && _streak.enabled && Time.time>=_streakUntil)_streak.enabled=false;}
    }
}
