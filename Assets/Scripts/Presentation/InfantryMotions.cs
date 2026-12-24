using UnityEngine;

namespace Strategy.Presentation
{
    [CreateAssetMenu(menuName="Strategy/Infantry motions")]
    public sealed class InfantryMotions : ScriptableObject
    {
        // Час нормалізовано до тривалості фази. Ключ при 0.5 відповідає моменту контакту леза.
        public AnimationCurve stride = new(new(0,0), new(.25f,1), new(.5f,0), new(.75f,-1), new(1,0));
        public AnimationCurve knee = new(new(0,1), new(.25f,0), new(.75f,0), new(1,1));
        [Header("Поворот на місці")]
        [Range(5, 30)] public float stepThreshold = 12;
        [Range(.08f, .25f)] public float turnStepDuration = .16f;
        [Range(.03f, .2f)] public float turnStepHeight = .115f;
        public AnimationCurve turnLift = new(new(0,0), new(.43f,1), new(1,0));
        [Header("Реакції та атаки")]
        public AnimationCurve flinch = new(new(0,0), new(.18f,1), new(.62f,-.22f), new(1,0));
        public AnimationCurve stumble = new(new(0,0), new(.32f,1), new(.59f,.98f), new(1,0));
        public AnimationCurve slashYaw = new(new(0,44), new(.28f,81), new(.5f,0), new(.73f,-55), new(1,44));
        public AnimationCurve slashPitch = new(new(0,16), new(.28f,-38), new(.5f,0), new(.73f,27), new(1,16));
        public AnimationCurve thrust = new(new(0,0), new(.26f,-.1f), new(.5f,.24f), new(.66f,.18f), new(1,0));
        public AnimationCurve brace = new(new(0,0), new(.12f,1), new(.5f,.27f), new(1,0));
        public AnimationCurve collapse = new(new(0,0), new(.42f,.23f), new(.79f,1), new(.91f,.96f), new(1,1));
    }
}
