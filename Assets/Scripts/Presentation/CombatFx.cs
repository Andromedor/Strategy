using Strategy.Core;
using Strategy.Maps;
using UnityEngine;
using UnityEngine.Rendering;

namespace Strategy.Presentation
{
    internal sealed class CombatFx : MonoBehaviour
    {
        private CombatFxProfile _profile;
        private BurstPool _jets, _fragments;
        private ImpactParticles _particles;
        private FieldEffects _field;
        private int _groundMask;
        private readonly Light[] _lights = new Light[6];
        private readonly float[] _litAt = new float[6];
        readonly float[] _duration = new float[6], _strength = new float[6];
        private int LightBudget => Application.isMobilePlatform ? 4 : 6;
        private float _releaseAt;
        private int _viewFrame = -1;
        private float _pixelsPerMetre;
        private bool _perspective;
        private Vector3 _eye, _forward;
#if UNITY_EDITOR
        internal bool SkipBurstsForProfiling { get; set; }
#endif

        internal static CombatFx InScene()
        {
            Transform root = RuntimeObjectContainer.Get("Combat FX");
            return root.TryGetComponent<CombatFx>(out var fx) ? fx : root.gameObject.AddComponent<CombatFx>();
        }

        private void Awake()
        {
            _groundMask = LayerMask.GetMask("Ground");
            _profile = Resources.Load<CombatFxProfile>("WeaponFX/Combat");
            _jets = new BurstPool(transform, _profile.muzzleJets, .2f, 24);
            _fragments = new BurstPool(transform, _profile.hotFragments, .8f, 40);
            _particles = new ImpactParticles(transform, _profile);
            if (UnityEngine.Camera.main is { } camera) camera.TryGetComponent(out _field);
            enabled = false;
        }

        // Масштаб проєкції спільний для всіх пострілів за кадр. Контрольна камера
        // мінікарти не має впливати на деталізацію основного виду.
        private bool IsSmall(Vector3 point, float scale)
        {
            // Keep a cheap readable particle variant at small projected sizes, even for heavy effects.
            if (_viewFrame != Time.frameCount)
            {
                _viewFrame = Time.frameCount;
                UnityEngine.Camera view = UnityEngine.Camera.main;
                _pixelsPerMetre = float.PositiveInfinity;
                _perspective = false;
                if (view != null && view.pixelHeight > 0)
                {
                    _pixelsPerMetre = .5f * view.pixelHeight * Mathf.Abs(view.projectionMatrix.m11);
                    _perspective = !view.orthographic;
                    _eye = view.transform.position;
                    _forward = view.transform.forward;
                }
            }
            float depth = _perspective ? Mathf.Max(.01f, Vector3.Dot(point - _eye, _forward)) : 1;
            return scale * _pixelsPerMetre < 10 * depth;
        }

        internal static bool InCameraView(UnityEngine.Camera view, Vector3 point, float margin = .12f)
        {
            if (!view) return true;
            Vector3 at = view.WorldToViewportPoint(point);
            return at.z >= view.nearClipPlane && at.z <= view.farClipPlane &&
                at.x >= -margin && at.x <= 1 + margin && at.y >= -margin && at.y <= 1 + margin;
        }

        private static bool Visible(Vector3 point) => FogOfWar.CanSee(LocalPlayerContext.LocalTeam, point);

        internal static bool CanShowTracer(Transform source, Vector3 start, Vector3 end) =>
            source && Visible(source.position) && Visible(start) && Visible(end);

        internal static bool CanShowProjectile(Vector3 position, GameObject launcher = null) =>
            Visible(position) && (!launcher || Visible(launcher.transform.position));

        internal static void SetTrailVisible(TrailRenderer trail, bool visible)
        {
            // Під час переходу з туману попередні точки не повинні розкрити місце пострілу.
            trail.Clear();
            trail.emitting = visible;
            trail.forceRenderingOff = !visible;
        }

        // true забороняє додаткові локальні ефекти як для дальніх, так і для прихованих пострілів.
        internal bool Muzzle(Vector3 point, Vector3 forward, ShotKind kind, bool machineGun = false, Transform source = null)
        {
            // Дуло може виступати у видиму клітинку, поки сам стрілець прихований.
            // Хост окремо перевіряє видимість джерела звуку для кожного одержувача.
            Vector3 origin = source ? source.position : point;
            BattleAudio.Emit(BattleAudio.Shot(kind, machineGun), origin);
            if (!Visible(origin) || !Visible(point) || !InCameraView(UnityEngine.Camera.main, point)) return true;
#if UNITY_EDITOR
            if (SkipBurstsForProfiling) return false;
#endif
            var style = _profile.Style(kind);
            float scale = style.muzzleScale;
            if (IsSmall(point, style.impactScale))
            {
                _particles.SmallMuzzle(point, forward, scale);
                return true;
            }
            bool played = _jets.TryPlay(point, Quaternion.LookRotation(forward), scale);
            _particles.Muzzle(point, forward, scale, !played);
            Wake();
            return false;
        }

        internal void Impact(Vector3 point, Vector3 normal, ShotKind kind)
        {
            BattleAudio.Emit(kind == ShotKind.Rifle || kind == ShotKind.Autocannon ? AudioCue.Impact : AudioCue.Explosion, point);
            if (!Visible(point) || !InCameraView(UnityEngine.Camera.main, point)) return;
#if UNITY_EDITOR
            if (SkipBurstsForProfiling) return;
#endif
            var style = _profile.Style(kind);
            if (_field && normal.y > .45f && kind != ShotKind.Rifle &&
                Physics.Raycast(point + Vector3.up * .4f, Vector3.down, out var ground, .95f,
                    _groundMask, QueryTriggerInteraction.Ignore))
                _field.GroundHit(ground.point, style.impactScale);
            if (IsSmall(point, style.impactScale))
            {
                _particles.SmallImpact(point, normal, style);
                return;
            }
            Vector3 outwards = (normal + Vector3.up * .35f).normalized;
            bool played = _fragments.TryPlay(point, Quaternion.FromToRotation(Vector3.up, outwards), style.impactScale);
            _particles.Impact(point, normal, style, !played);
            if (style.impactScale >= .7f)
                LightBlast(point + normal * (.65f * style.impactScale), style.impactScale);
            Wake();
        }

        internal void Ricochet(Vector3 point, Vector3 direction)
        {
            BattleAudio.Emit(AudioCue.Ricochet, point);
            if (!Visible(point) || !InCameraView(UnityEngine.Camera.main, point)) return;
#if UNITY_EDITOR
            if (SkipBurstsForProfiling) return;
#endif
            _particles.Ricochet(point, direction);
        }

        internal TrailRenderer StyleShell(MeshRenderer shell)
        {
            shell.sharedMaterial = _profile.shell;
            shell.shadowCastingMode = ShadowCastingMode.Off;
            var trail = shell.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = _profile.streak;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.time = .14f;
            trail.startWidth = .2f;
            trail.endWidth = .02f;
            trail.startColor = new Color(1, .87f, .56f);
            trail.endColor = new Color(1, .38f, .12f, 0);
            return trail;
        }

        private void LightBlast(Vector3 point, float scale) =>
            FlashMuzzle(point, 4.2f*scale, 12f*scale, .19f);

        // Один глобальний ліміт для спалахів гармат і вибухів; ближча подія
        // замінює найдальшу активну, а не випадкове світло.
        internal void FlashMuzzle(Vector3 point,float range,float intensity,float duration)
        {
            if (!Visible(point) || !InCameraView(UnityEngine.Camera.main, point)) return;
            var camera=UnityEngine.Camera.main;
            Vector3 eye=camera ? camera.transform.position : point;
            float distance=(point-eye).sqrMagnitude;

            int slot=-1;
            float farthest=distance;
            int budget=LightBudget;
            for(int i=0;i<budget;i++)
            {
                if(!_lights[i] || !_lights[i].enabled || Time.time-_litAt[i]>=_duration[i])
                {slot=i;break;}
                float existing=(_lights[i].transform.position-eye).sqrMagnitude;
                if(existing>farthest){farthest=existing;slot=i;}
            }
            if(slot<0)return;
            if(!_lights[slot])
            {
                var go=new GameObject("Pooled combat flash");
                go.transform.SetParent(transform,false);
                var light=go.AddComponent<Light>();
                light.type=LightType.Point;
                light.color=new Color(1,.53f,.16f);
                light.shadows=LightShadows.None;
                _lights[slot]=light;
            }
            var flash=_lights[slot];
            flash.transform.position=point;
            flash.range=range;
            flash.intensity=intensity;
            flash.enabled=true;
            _strength[slot]=intensity;
            _duration[slot]=Mathf.Max(.015f,duration);
            _litAt[slot]=Time.time;
            Wake();
        }

        private void Wake()
        {
            enabled = true;
            _releaseAt = Time.time + .85f;
        }

        private void Update()
        {
            _jets.ReleaseExpired();
            _fragments.ReleaseExpired();
            for (int i = 0; i < _lights.Length; i++)
            {
                var light = _lights[i];
                if (light == null || !light.enabled) continue;
                float fade = Mathf.Clamp01(1 - (Time.time - _litAt[i]) / _duration[i]);
                light.intensity = _strength[i] * fade * fade;
                light.enabled = i < LightBudget && fade > 0 && Visible(light.transform.position) && InCameraView(UnityEngine.Camera.main, light.transform.position);
            }
            if (Time.time >= _releaseAt) enabled = false;
        }
    }
}
