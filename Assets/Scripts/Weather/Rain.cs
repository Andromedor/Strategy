using UnityEngine;

namespace Strategy.Weather
{
    public sealed class Rain : MonoBehaviour
    {
        [SerializeField] private float _rainIntervalFrom = 50f, _rainIntervalTo = 95f;
        [SerializeField] private float _rainIntensity = .58f, _normalIntensity = 1.46f;
        [SerializeField, Min(16f)] private float _transitionDuration = 16;
        [SerializeField] private Light _light;
        private readonly System.Random _weather = new(5347);
        private float _next, _phase;
        private bool _storm;
        public float Strength { get; private set; }

#if UNITY_EDITOR
        public void Configure(Light sun)
        {
            _light=sun;
            _rainIntervalFrom=50; _rainIntervalTo=95; _transitionDuration=16;
            _rainIntensity=.58f; _normalIntensity=1.46f;
            Apply(0);
        }
#endif

        private void OnEnable()
        {
            _storm=false;_phase=0;
            _next=Time.time+_rainIntervalFrom;
            Apply(0);
        }

        private void OnDisable()=>Shader.SetGlobalFloat("_FieldRain",0);

        private void Update()
        {
            if(Time.time>=_next)
            {
                _storm=!_storm;
                _next=Time.time+Mathf.Lerp(_rainIntervalFrom,_rainIntervalTo,(float)_weather.NextDouble());
            }
            float phase=Mathf.MoveTowards(_phase,_storm?1:0,Time.deltaTime/Mathf.Max(16f,_transitionDuration));
            if(phase==_phase)return;
            _phase=phase;
            Apply(Mathf.SmoothStep(0,1,_phase));
        }

        public void Apply(float amount)
        {
            Strength=Mathf.Clamp01(amount);
            Shader.SetGlobalFloat("_FieldRain",Strength);
            RenderSettings.fogColor=Color.Lerp(new Color(.63f,.7f,.74f),new Color(.43f,.5f,.57f),Strength);
            RenderSettings.fogDensity=Mathf.Lerp(.0024f,.0065f,Strength);
            if(!_light)return;
            _light.intensity=Mathf.Lerp(_normalIntensity,_rainIntensity,Strength*.72f);
            _light.color=Color.Lerp(new Color(1,.93f,.79f),new Color(.66f,.79f,1),Strength);
            _light.shadowStrength=Mathf.Lerp(.86f,.48f,Strength);
        }
    }
}
