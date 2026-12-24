using UnityEngine;

namespace Strategy.Presentation
{
    public sealed class WreckMotion : MonoBehaviour
    {
        [SerializeField, Min(.1f)] private float _impulse = 4;
        [SerializeField, Min(2)] private float _lifetime = 5;
        private struct Fragment
        {
            public Transform Pivot;
            public Vector3 Center, Velocity, Spin, Offset;
            public float Floor;
            public bool Landed;
        }

        private Fragment[] _pieces;
        private float _elapsed;
        public bool IsFalling => _pieces != null;

        public void Release(MeshRenderer[] parts)
        {
            if (IsFalling) return;
            // Від'єднуємо лише наявну графіку. Логічний об'єкт, колайдери та вибір зникають одразу.
            transform.SetParent(null, true);
            _pieces = new Fragment[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                MeshRenderer part = parts[i];
                if (!part.enabled) continue;
                Transform pivot = part.transform;
                pivot.SetParent(transform, true);
                Vector3 center = part.bounds.center;
                Vector3 radial = Vector3.ProjectOnPlane(center - transform.position, Vector3.up);
                float phase = i * 2.4f;
                Vector3 direction = new(Mathf.Cos(phase), 0, Mathf.Sin(phase));
                float weight = Mathf.Clamp(1 / (1 + part.bounds.extents.magnitude * .55f), .18f, 1);
                _pieces[i] = new Fragment
                {
                    Pivot = pivot, Center = center, Offset = part.localBounds.center,
                    Velocity = (radial.normalized + direction * .45f + Vector3.up * 1.6f) * (_impulse * weight),
                    Spin = new Vector3(direction.z, .5f, direction.x) * (340 * weight),
                    Floor = transform.position.y + part.bounds.extents.y * .43f
                };
            }
            enabled = true;
        }

        private void Update()
        {
            if (!IsFalling) return;
            float dt = Time.deltaTime;
            _elapsed += dt;
            for (int i = 0; i < _pieces.Length; i++)
            {
                ref Fragment piece = ref _pieces[i];
                if (piece.Pivot == null || piece.Landed) continue;
                piece.Velocity.y -= 15 * dt;
                piece.Center += piece.Velocity * dt;
                piece.Pivot.Rotate(piece.Spin * dt);
                if (piece.Center.y < piece.Floor && piece.Velocity.y < 0)
                {
                    piece.Center.y = piece.Floor;
                    piece.Velocity = Vector3.Reflect(piece.Velocity, Vector3.up) * .26f;
                    piece.Spin *= .36f;
                    piece.Landed = piece.Velocity.y < .85f;
                }
                piece.Pivot.position = piece.Center - piece.Pivot.TransformVector(piece.Offset);
            }
            if (_elapsed > _lifetime - 1) transform.position += Vector3.down * (dt * _impulse);
            if (_elapsed >= _lifetime) Destroy(gameObject);
        }
    }
}
