using UnityEngine;

namespace Strategy.Presentation
{
    // Лише параметри GPU, без Cloth, фізики, копій матеріалів або сіток.
    internal sealed class InfantryFabricMotion
    {
        private static readonly int Motion = Shader.PropertyToID("_ClothMotion");
        private readonly MeshRenderer[] _parts;
        private readonly MaterialPropertyBlock _block = new();
        private Vector2 _offset, _velocity;
        private float _phase;

        internal InfantryFabricMotion(Transform coat,Transform torso,Transform ties)
        {
            _parts = new[] { Renderer(coat), Renderer(torso), Renderer(ties) };
        }

        private static MeshRenderer Renderer(Transform part)
        {
            if(part==null || !part.TryGetComponent(out MeshFilter filter) || filter.sharedMesh==null ||
                !filter.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord3)) return null;
            return part.GetComponent<MeshRenderer>();
        }

        internal void Reset(float phase)
        {
            _phase=phase;
            _offset=_velocity=Vector2.zero;
            Publish(Vector4.zero);
        }

        internal void Update(float dt, float speed, Vector3 direction, float turn, float stride, float pressure)
        {
            float strength=Mathf.Clamp01(speed/4f);
            Vector2 drag=-new Vector2(direction.x,direction.z)*(.045f*strength);
            drag.x+=turn*.027f;
            drag.y+=pressure*.012f;
            _offset=Vector2.SmoothDamp(_offset,drag,ref _velocity,.17f,.7f,dt);
            _phase=Mathf.Repeat(_phase + dt*(2.2f+stride*4f),Mathf.PI*2f);
            Publish(new Vector4(_offset.x,_offset.y,_phase,.28f+.72f*strength));
        }

        private void Publish(Vector4 value)
        {
            foreach(var part in _parts)
            {
                if(part==null) continue;
                part.GetPropertyBlock(_block);
                _block.SetVector(Motion,value);
                part.SetPropertyBlock(_block);
            }
        }
    }
}