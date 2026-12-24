using UnityEngine;
using UnityEngine.VFX;

namespace Strategy.Presentation
{
    // Кожен екземпляр симулюється в локальних координатах і зберігає позу до згасання останньої іскри.
    internal sealed class BurstPool
    {
        private readonly Transform _parent;
        private readonly VisualEffectAsset _graph;
        private readonly float _duration;
        private readonly VisualEffect[] _effects;
        private readonly float[] _expires;
        private int _allocated;

        public BurstPool(Transform parent, VisualEffectAsset graph, float duration, int capacity)
        {
            _parent = parent;
            _graph = graph;
            _duration = duration;
            _effects = new VisualEffect[capacity];
            _expires = new float[capacity];
        }

        public bool TryPlay(Vector3 position, Quaternion rotation, float scale)
        {
            if (_graph == null || !SystemInfo.supportsComputeShaders) return false;
            int i = 0;
            while (i < _allocated && _expires[i] > Time.time) i++;
            if (i == _effects.Length) return false;
            if (i == _allocated)
            {
                var go = new GameObject(_graph.name);
                go.SetActive(false);
                go.transform.SetParent(_parent, false);
                var effect = go.AddComponent<VisualEffect>();
                effect.visualEffectAsset = _graph;
                _effects[_allocated++] = effect;
            }
            var instance = _effects[i].transform;
            instance.gameObject.SetActive(false);
            instance.SetPositionAndRotation(position, rotation);
            instance.localScale = Vector3.one * scale;
            // Активація сама посилає OnPlay, дублювати викликом Play не потрібно.
            instance.gameObject.SetActive(true);
            _expires[i] = Time.time + _duration;
            return true;
        }

        public void ReleaseExpired()
        {
            for (int i = 0; i < _allocated; i++)
            {
                if (_expires[i] == 0 || _expires[i] > Time.time) continue;
                _effects[i].gameObject.SetActive(false);
                _expires[i] = 0;
            }
        }
    }
}
