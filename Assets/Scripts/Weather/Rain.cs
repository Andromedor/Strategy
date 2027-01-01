using UnityEngine;

namespace Strategy.Weather
{
    public sealed class Rain : MonoBehaviour
    {
        [SerializeField] private float _rainIntervalFrom = 50f, _rainIntervalTo = 95f;
        [SerializeField] private float _rainIntensity = .58f, _normalIntensity = 1.46f;
        [SerializeField, Min(16f)] private float _transitionDuration = 16;
        [SerializeField] private Light _light;
        [SerializeField, Min(0)] private float _dayLengthSeconds = 1200f;
        [SerializeField, Range(0,1)] private float _initialTimeOfDay = .4f;
        private readonly System.Random _weather = new(5347);
        private float _next, _phase;
        private bool _storm;
        public float Strength { get; private set; }
        public float TimeOfDay { get; private set; }
        public float NightFactor { get; private set; }
        private float _dayAmbient = 1f, _dayReflection = 1f;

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
            _dayAmbient=RenderSettings.ambientIntensity; _dayReflection=RenderSettings.reflectionIntensity;
            SetTimeOfDay(_initialTimeOfDay);
            Apply(0);
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat("_FieldRain",0);
            RenderSettings.ambientIntensity=_dayAmbient;
            RenderSettings.reflectionIntensity=_dayReflection;
        }

        public void SetTimeOfDay(float normalized)
        {
            TimeOfDay=Mathf.Repeat(normalized,1f);
            // Північ = 0, полудень = .5; сутінки плавно змінюють світло.
            float solar=-Mathf.Cos(TimeOfDay*Mathf.PI*2);
            NightFactor=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.18f,.16f,solar));
            ApplyEnvironment();
        }

        private void Update()
        {
            if(_dayLengthSeconds>0)
            {
                float previous=NightFactor;
                TimeOfDay=Mathf.Repeat(TimeOfDay+Time.deltaTime/_dayLengthSeconds,1f);
                float solar=-Mathf.Cos(TimeOfDay*Mathf.PI*2);
                NightFactor=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.18f,.16f,solar));
                if(!Mathf.Approximately(previous,NightFactor))ApplyEnvironment();
            }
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
            ApplyEnvironment();
        }

        private void ApplyEnvironment()
        {
            float day=1-NightFactor;
            var fog=Color.Lerp(new Color(.63f,.7f,.74f),new Color(.43f,.5f,.57f),Strength);
            RenderSettings.fogColor=Color.Lerp(new Color(.15f,.20f,.29f),fog,day);
            RenderSettings.fogDensity=Mathf.Lerp(.0024f,.0065f,Strength);
            RenderSettings.ambientIntensity=_dayAmbient*Mathf.Lerp(.48f,1f,day);
            RenderSettings.reflectionIntensity=_dayReflection*Mathf.Lerp(.5f,1f,day);
            if(!_light)return;
            _light.intensity=Mathf.Lerp(_normalIntensity,_rainIntensity,Strength*.72f)*Mathf.Lerp(.23f,1f,day);
            var sun=Color.Lerp(new Color(1,.93f,.79f),new Color(.66f,.79f,1),Strength);
            _light.color=Color.Lerp(new Color(.48f,.63f,.92f),sun,day);
            _light.shadowStrength=Mathf.Lerp(.86f,.48f,Strength)*Mathf.Lerp(.65f,1f,day);
        }
    }
}