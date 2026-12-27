using UnityEngine;

namespace Strategy.Presentation
{
    // Невелика корекція опорної стопи й нерівностей тільки для близьких моделей.
    // Не змінює навігацію, колайдери чи бойові параметри.
    internal struct InfantryFootContact
    {
        private bool _planted, _sampled;
        private Vector3 _anchor, _sample;
        private float _nextProbe, _height, _goalHeight;

        internal void Adjust(Transform root, ref Vector3 sole, float phase, float stride, int detail,
            float rootGround, int mask, float dt)
        {
            if (detail > 0)
            {
                _planted = _sampled = false;
                _height = _goalHeight = 0f;
                return;
            }
            Vector3 world = root.TransformPoint(sole);
            bool stance = stride > .22f && phase > .25f && phase < .75f;
            if (stance)
            {
                if (!_planted) _anchor = world;
                _planted = true;
                Vector3 correction = _anchor - world;
                correction.y = 0f;
                float blend = Mathf.Sin((phase - .25f) * Mathf.PI * 2f);
                world += Vector3.ClampMagnitude(correction, .18f) * Mathf.Clamp01(blend);
                sole = root.InverseTransformPoint(world);
            }
            else _planted = false;

            if (!_sampled || (Time.time >= _nextProbe && (world - _sample).sqrMagnitude > .025f))
            {
                _sampled = true;
                _sample = world;
                _nextProbe = Time.time + .16f;
                _goalHeight = Physics.Raycast(world + Vector3.up*.65f, Vector3.down, out RaycastHit hit, 1.55f,
                    mask, QueryTriggerInteraction.Ignore)
                    ? Mathf.Clamp(root.InverseTransformPoint(hit.point).y - rootGround, -.22f, .22f) : 0f;
            }
            _height = Mathf.MoveTowards(_height, _goalHeight, dt * 1.8f);
            sole.y += _height;
        }
    }
}