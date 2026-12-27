using UnityEngine;

namespace Strategy.Presentation
{
    [DisallowMultipleComponent]
    public sealed class InfantryVisualLod : MonoBehaviour
    {
        [SerializeField] private MeshFilter[] _parts;
        [SerializeField] private Mesh[] _high, _medium, _far;
        private int _level = -1;

        public int Level => _level;

        private void OnEnable() { _level = -1; Apply(0); }

        internal void Apply(int level)
        {
            level = Mathf.Clamp(level, 0, 2);
            if (_level == level) return;
            _level = level;
            Mesh[] meshes = level == 0 ? _high : level == 1 ? _medium : _far;
            if (_parts == null || meshes == null || meshes.Length != _parts.Length) return;
            for (int i=0;i<_parts.Length;i++)
                if (_parts[i] != null && meshes[i] != null) _parts[i].sharedMesh = meshes[i];
        }
    }
}