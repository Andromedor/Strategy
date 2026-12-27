using UnityEngine;
namespace Strategy.Data
{
    public enum DefenseRole { Infantry, Armour, Area }
    [CreateAssetMenu(menuName="RTS/Defense profile")]
    public sealed class DefenseProfile : ScriptableObject
    {
        [SerializeField] private DefenseRole _role;
        [SerializeField, Min(.1f)] private float _range=15f;
        [SerializeField, Min(.1f)] private float _interval=1f;
        [SerializeField, Min(0f)] private float _damage=8f;
        [SerializeField, Min(0f)] private float _area=3f;
        public DefenseRole Role=>_role;
        public float Range=>_range;
        public float Interval=>_interval;
        public float Damage=>_damage;
        public float Area=>_area;
    }
}