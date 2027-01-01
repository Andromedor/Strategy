using Strategy.Core;
using Strategy.Maps;
using Strategy.Presentation;
using UnityEngine;

namespace Strategy.Buildings
{
    /// <summary>Візуальний обвал. Єдине джерело HP та зайняття — BattlefieldInterior.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(BattlefieldInterior))]
    public sealed class DestructibleBuilding : MonoBehaviour
    {
        [SerializeField, Min(.1f)] private float _collapseDuration = 1.2f;
        [SerializeField, Range(.1f, .9f)] private float _smokeThreshold = .5f;
        [SerializeField] private Transform _smokePoint;
        private BattlefieldInterior _interior;
        private GameObject _ruins, _proxy;
        private Renderer[] _ruinRenderers;
        private bool[] _ruinRendererState;
        private Vector3 _origin;
        private float _collapseHeight, _collapseStarted, _nextSmoke, _scale = 1;
        private bool _smoking;

        public float MaxHealth => _interior ? _interior.MaxHealth : GetComponent<BattlefieldInterior>().MaxHealth;
        public float CurrentHealth => _interior ? _interior.CurrentHealth : GetComponent<BattlefieldInterior>().CurrentHealth;
        public bool IsCollapsing => _proxy != null;
        public bool IsSmoking => _smoking;

        internal void Bind(BattlefieldInterior interior, GameObject ruins)
        {
            _interior = interior;
            _ruins = ruins;
            if (_ruins)
            {
                _ruinRenderers = _ruins.GetComponentsInChildren<Renderer>(true);
                _ruinRendererState = new bool[_ruinRenderers.Length];
                for (int i = 0; i < _ruinRenderers.Length; i++) _ruinRendererState[i] = _ruinRenderers[i].enabled;
            }
            enabled = false;
        }

        public void TakeDamage(float amount)
        {
            var health = _interior ? _interior : GetComponent<BattlefieldInterior>();
            if (health) health.TakeDamage(amount);
        }

        internal void OnHealthChanged(float hp, float maxHealth)
        {
            bool wasSmoking = _smoking;
            _smoking = maxHealth > 0 && hp > 0 && hp < maxHealth * _smokeThreshold;
            if (_smoking) { if (!wasSmoking) _nextSmoke = Time.time; enabled = true; }
            else if (!IsCollapsing) enabled = false;
        }

        internal void PrepareCollapse(bool animate)
        {
            FinishCollapse();
            _smoking = false;
            if (!animate || !FogOfWar.CanSee(LocalPlayerContext.LocalTeam, transform.position)) return;

            // Тимчасова копія лише видимих рендерерів зі спільними mesh/material:
            // жодних скриптів, колайдерів або NavMeshObstacle.
            var renderers = GetComponentsInChildren<MeshRenderer>(false);
            _proxy = new GameObject(name + "_CollapseVisual") { hideFlags = HideFlags.DontSave };
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(_proxy, gameObject.scene);
            _origin = _proxy.transform.position = transform.position;
            float min = _origin.y, max = min;
            var properties = new MaterialPropertyBlock();
            foreach (var original in renderers)
            {
                if (!original.enabled || (_ruins && original.transform.IsChildOf(_ruins.transform)) ||
                    !original.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                var part = new GameObject(original.name) { layer = original.gameObject.layer };
                part.transform.SetParent(_proxy.transform, false);
                part.transform.SetPositionAndRotation(original.transform.position, original.transform.rotation);
                part.transform.localScale = original.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = original.sharedMaterials;
                renderer.shadowCastingMode = original.shadowCastingMode;
                renderer.receiveShadows = original.receiveShadows;
                renderer.renderingLayerMask = original.renderingLayerMask;
                original.GetPropertyBlock(properties);
                if (!properties.isEmpty) renderer.SetPropertyBlock(properties);
                min = Mathf.Min(min, original.bounds.min.y);
                max = Mathf.Max(max, original.bounds.max.y);
            }
            if (_proxy.transform.childCount == 0) { FinishCollapse(); return; }
            _collapseHeight = Mathf.Clamp(max - min + .4f, .5f, 15f);
            _scale = Mathf.Clamp(_collapseHeight * .22f, .45f, 2.5f);
            _collapseStarted = Time.time;
            enabled = true;
        }

        internal void GameplayDestroyed(bool animate)
        {
            // Колізії та укриття руїн вже активні; приховано тільки Renderer до завершення осідання.
            _smoking = false;
            SetRuinRenderers(!IsCollapsing);
            if (animate && FogOfWar.CanSee(LocalPlayerContext.LocalTeam, transform.position))
            {
                FieldEffects.EmitCollapseDust(transform.position, _scale);
                CraterPoolManager.SpawnCrater(transform.position, Mathf.Clamp(_scale * 2.3f, 1.2f, 5f));
            }
            if (!IsCollapsing) enabled = false;
        }

        internal void RestoreVisual(float health, float maxHealth)
        {
            FinishCollapse();
            OnHealthChanged(health, maxHealth);
        }

        private void Update()
        {
            if (_proxy)
            {
                float elapsed = Time.time - _collapseStarted;
                float t = Mathf.Clamp01(elapsed / _collapseDuration);
                float shake = .13f * (1f - t);
                _proxy.transform.position = _origin + new Vector3(
                    Mathf.Sin(elapsed * 47f) * shake, -_collapseHeight * t * t, Mathf.Sin(elapsed * 39f) * shake);
                if (t >= 1f) { FinishCollapse(); enabled = _smoking; }
                return;
            }
            if (!_smoking || !_interior || _interior.IsDestroyed)
            {
                _smoking = false;
                enabled = false;
                return;
            }
            if (Time.time < _nextSmoke) return;
            _nextSmoke = Time.time + .65f + Mathf.Abs(transform.position.x % 3) * .12f;
            Vector3 point = _smokePoint ? _smokePoint.position : transform.position + Vector3.up * 1.8f;
            // Спільний GPU-шар диму, а не окрема симуляція для кожної будівлі.
            FieldEffects.EmitBuildingSmoke(point, .7f);
        }

        private void SetRuinRenderers(bool visible)
        {
            if (_ruinRenderers == null) return;
            for (int i = 0; i < _ruinRenderers.Length; i++)
                if (_ruinRenderers[i]) _ruinRenderers[i].enabled = visible && _ruinRendererState[i];
        }

        private void FinishCollapse()
        {
            if (_proxy)
            {
                _proxy.SetActive(false);
                Destroy(_proxy);
                _proxy = null;
            }
            SetRuinRenderers(true);
        }

        private void OnDisable() => FinishCollapse();
        private void OnDestroy() => FinishCollapse();
    }
}