using System.Collections;
using Strategy.Presentation;
using UnityEngine;

namespace Strategy.Units
{
    /// <summary>
    /// Відтворює відкат, спалах та дим для одиночного ствола техніки або зброї піхотинця.
    /// </summary>
    public class TankCannonEffects : MonoBehaviour
    {
        [SerializeField] private Transform _gun;
        [SerializeField] private Transform _muzzle;
        [SerializeField] private Vector3 _recoilLocalDirection = Vector3.back;
        [SerializeField] private float _recoilDistance = 0.35f;
        [SerializeField] private float _recoilBackDuration = 0.045f;
        [SerializeField] private float _recoilReturnDuration = 0.16f;
        [SerializeField] private int _flashParticles = 18;
        [SerializeField] private int _smokeParticles = 24;
        [SerializeField] private bool _useMuzzleLight = true;

        private ParticleSystem _muzzleFlash;
        private ParticleSystem _smoke;
        private Light _muzzleLight;
        private bool _infantry;
        private UnitCombat _weapon;
        private Coroutine _recoilCoroutine;
        private Coroutine _lightCoroutine;
        private Vector3 _gunRestLocalPosition;
        private bool _hasGunRestPosition;

        private void Awake()
        {
            EnsureReady();
        }

        private void OnDestroy()
        {
            // Після відділення моделі її дуло може пережити бойовий компонент.
            if (_muzzleLight != null) _muzzleLight.enabled = false;
            if (_muzzleFlash != null) _muzzleFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_smoke != null) _smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>
        /// Призначає посилання на гармату та дуло, якщо вони ще не встановлені в Інспекторі, потім
        /// викликає EnsureReady для побудови систем частинок.
        /// </summary>
        public void Configure(Transform gun, Transform muzzle)
        {
            if (_gun == null)
                _gun = gun;

            if (_muzzle == null)
                _muzzle = muzzle;

            EnsureReady();
        }

        /// <summary>
        /// Запускає спалахи систем частинок дула та диму, починає корутину відкату гармати,
        /// та спалахує підсвітку дула (якщо увімкнено). Будь-який поточний відкат/світло перезапускається.
        /// </summary>
        public void PlayShotEffect()
        {
            EnsureReady();

            bool compact = _muzzle != null &&
                CombatFx.InScene().Muzzle(_muzzle.position, _muzzle.forward, CombatFxProfile.Classify(_weapon));

            if (!compact && _muzzleFlash != null)
                _muzzleFlash.Emit(_flashParticles);

            if (!compact && _smoke != null)
                _smoke.Emit(_smokeParticles);

            if (_gun != null)
            {
                if (_recoilCoroutine != null)
                    StopCoroutine(_recoilCoroutine);

                _recoilCoroutine = StartCoroutine(PlayRecoil());
            }

            if (!compact && _useMuzzleLight && _muzzleLight != null)
            {
                if (_lightCoroutine != null)
                    StopCoroutine(_lightCoroutine);

                _lightCoroutine = StartCoroutine(FlashMuzzleLight());
            }
        }

        /// <summary>
        /// Ліниво ініціалізує всі об'єкти під час виконання: записує позицію спокою гармати, створює
        /// системи частинок спалаху та диму, та за потреби створює точкове світло дула.
        /// </summary>
        private void EnsureReady()
        {
            if (_gun != null && !_hasGunRestPosition)
            {
                _gunRestLocalPosition = _gun.localPosition;
                _hasGunRestPosition = true;
            }

            if (_muzzle == null)
                return;

            if (_muzzleFlash == null)
            {
                _infantry = TryGetComponent<InfantryLoadout>(out _);
                _weapon = GetComponent<UnitCombat>();
                _muzzleFlash = CreateMuzzleFlash();
            }

            if (_smoke == null)
                _smoke = CreateSmoke();

            if (_useMuzzleLight && _muzzleLight == null)
                _muzzleLight = CreateMuzzleLight();
        }

        /// <summary>
        /// Будує та повертає систему частинок спалаху дула у формі конуса як дочірній об'єкт _muzzle;
        /// використовує вибухи на основі Emit замість безперервного випромінювання.
        /// </summary>
        private ParticleSystem CreateMuzzleFlash()
        {
            ParticleSystem particles = CreateParticleSystem("Muzzle Flash");

            ParticleSystem.MainModule main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = _infantry ? new ParticleSystem.MinMaxCurve(.035f, .057f) : new ParticleSystem.MinMaxCurve(.035f, .08f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.6f, 4.6f);
            main.startSize = _infantry ? new ParticleSystem.MinMaxCurve(.14f, .28f) : new ParticleSystem.MinMaxCurve(.35f, .8f);
            main.maxParticles = Mathf.Max(1, _flashParticles * 2);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.92f, 0.34f, 0.95f),
                new Color(1f, 0.38f, 0.08f, 0.8f));

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = _infantry ? 7f : 12f;
            shape.radius = _infantry ? .015f : .04f;

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = _infantry ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            renderer.lengthScale = 1.75f;
            renderer.velocityScale = .008f;
            renderer.sharedMaterial = Resources.Load<Material>("WeaponFX/Flash");
            renderer.sortingFudge = 2f;

            return particles;
        }

        /// <summary>
        /// Будує та повертає систему частинок диму з ширшим конусом як дочірній об'єкт _muzzle, з
        /// градієнтом затухання альфа за час існування.
        /// </summary>
        private ParticleSystem CreateSmoke()
        {
            ParticleSystem particles = CreateParticleSystem("Muzzle Smoke");

            ParticleSystem.MainModule main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = _infantry ? new ParticleSystem.MinMaxCurve(.22f, .4f) : new ParticleSystem.MinMaxCurve(.45f, .9f);
            main.startSpeed = _infantry ? new ParticleSystem.MinMaxCurve(.55f, 1.35f) : new ParticleSystem.MinMaxCurve(.75f, 3.35f);
            main.startSize = _infantry ? new ParticleSystem.MinMaxCurve(.12f, .22f) : new ParticleSystem.MinMaxCurve(.28f, .7f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.maxParticles = Mathf.Max(1, _smokeParticles * 4);
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, .65f, 1, 1.9f));
            var drift = particles.velocityOverLifetime;
            drift.enabled = true;
            drift.space = ParticleSystemSimulationSpace.World;
            drift.y = .48f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(.78f, .77f, .74f, .46f),
                new Color(.49f, .48f, .46f, .21f));

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 20f;
            shape.radius = 0.08f;

            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.5f, 0.48f, 0.44f), 0f),
                    new GradientColorKey(new Color(0.25f, 0.24f, 0.22f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.45f, 0f),
                    new GradientAlphaKey(0.12f, 0.45f),
                    new GradientAlphaKey(0f, 1f)
                });
            color.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = Resources.Load<Material>("WeaponFX/Smoke");
            renderer.sortingFudge = 1f;

            return particles;
        }

        /// <summary>
        /// Створює новий GameObject із компонентом ParticleSystem як дочірній об'єкт _muzzle;
        /// зупиняє систему одразу, щоб запобігти автовідтворенню.
        /// </summary>
        private ParticleSystem CreateParticleSystem(string objectName)
        {
            GameObject particleObject = new GameObject(objectName);
            particleObject.layer = gameObject.layer;
            particleObject.transform.SetParent(_muzzle, false);
            particleObject.transform.localPosition = Vector3.zero;
            particleObject.transform.localRotation = Quaternion.identity;

            ParticleSystem particles = particleObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            return particles;
        }

        /// <summary>
        /// Створює помаранчеве точкове світло у позиції дула, спочатку вимкнене, готове для
        /// корутини FlashMuzzleLight.
        /// </summary>
        private Light CreateMuzzleLight()
        {
            GameObject lightObject = new GameObject("Muzzle Light");
            lightObject.layer = gameObject.layer;
            lightObject.transform.SetParent(_muzzle, false);
            lightObject.transform.localPosition = Vector3.zero;
            lightObject.transform.localRotation = Quaternion.identity;

            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.62f, 0.18f);
            light.range = _infantry ? 1.45f : 4f;
            light.intensity = 0f;
            light.enabled = false;

            return light;
        }

        /// <summary>
        /// Корутина, що миттєво переміщує гармату до позиції відкату за _recoilBackDuration, потім
        /// повертає її до позиції спокою за _recoilReturnDuration, використовуючи інтерполяцію smooth-step.
        /// </summary>
        private IEnumerator PlayRecoil()
        {
            if (!_hasGunRestPosition)
                yield break;

            Vector3 recoilDirection = _recoilLocalDirection.sqrMagnitude > 0.001f
                ? _recoilLocalDirection.normalized
                : Vector3.back;
            Vector3 currentPosition = _gun.localPosition;
            Vector3 recoilPosition = _gunRestLocalPosition + recoilDirection * _recoilDistance;

            yield return MoveGun(currentPosition, recoilPosition, _recoilBackDuration);
            yield return MoveGun(recoilPosition, _gunRestLocalPosition, _recoilReturnDuration);

            _gun.localPosition = _gunRestLocalPosition;
            _recoilCoroutine = null;
        }

        /// <summary>
        /// Корутина, що плавно переміщує локальну позицію гармати з 'from' в 'to' за duration
        /// секунд, використовуючи Mathf.SmoothStep для плавного входу/виходу.
        /// </summary>
        private IEnumerator MoveGun(Vector3 from, Vector3 to, float duration)
        {
            if (duration <= 0f)
            {
                _gun.localPosition = to;
                yield break;
            }

            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                t = Mathf.SmoothStep(0f, 1f, t);
                _gun.localPosition = Vector3.LerpUnclamped(from, to, t);
                yield return null;
            }

            _gun.localPosition = to;
        }

        /// <summary>
        /// Корутина, що вмикає підсвітку дула на повну інтенсивність на 45 мс, потім вимикає її.
        /// </summary>
        private IEnumerator FlashMuzzleLight()
        {
            _muzzleLight.enabled = true;
            _muzzleLight.intensity = _infantry ? 2.2f : 8f;
            yield return new WaitForSeconds(0.045f);
            _muzzleLight.intensity = 0f;
            _muzzleLight.enabled = false;
            _lightCoroutine = null;
        }
    }
}
