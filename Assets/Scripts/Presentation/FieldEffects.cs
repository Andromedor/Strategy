using System.Collections.Generic;
using Strategy.Core;
using Strategy.Maps;
using Strategy.Units;
using Strategy.Weather;
using UnityEngine;
using UnityEngine.Rendering;

namespace Strategy.Presentation
{
    // Команди емісії зберігають лише початкові умови. Положення кожної частинки обчислює GPU.
    [RequireComponent(typeof(UnityEngine.Camera))]
    public sealed class FieldEffects : MonoBehaviour
    {
        [SerializeField] Material _aerosol, _shaft;
        [SerializeField] Vector3[] _poles;
        [SerializeField] Vector2Int[] _roads;
        [SerializeField] Renderer _soil;
        [SerializeField] Mesh _fogSurface;
        [SerializeField] Rain _weather;
        const int Capacity=768, RainCards=640;
        readonly HashSet<Vector2Int> _asphalt=new();
        readonly Vector4[] _seeds=new Vector4[Capacity*3];
        readonly Light[] _lights=new Light[6];
        readonly float[] _scores=new float[6];
        readonly Vector3[] _origins=new Vector3[6], _directions=new Vector3[6];
        readonly Transform[] _vehicles=new Transform[6];
        MaterialPropertyBlock _groundBlock, _particles;
        readonly MaterialPropertyBlock[] _cones=new MaterialPropertyBlock[6];
        readonly MeshRenderer[] _shafts=new MeshRenderer[6];
        Mesh _sprayMesh, _spotMesh;
        MeshRenderer _spray;
        GraphicsBuffer _buffer;
        UnityEngine.Camera _view;
        Texture _visibility;
        float _next, _till, _wet=-1;
        int _write, _cursor, _quality;
        bool _changed;
        public Bounds GroundBounds=>_soil.bounds;

#if UNITY_EDITOR
        public void Configure(Material aerosol,Material shaft,Vector3[] poles,Vector2Int[] roads,Renderer ground,Rain rain,Mesh fogSurface)
        {
            _aerosol=aerosol; _shaft=shaft; _poles=poles; _roads=roads; _soil=ground; _weather=rain;
            _fogSurface=fogSurface;
        }
        public int Emitted {get;private set;}
        public int LightCount {get;private set;}
#endif
        // Одна статична сітка на весь бюджет. Z вершини — індекс команди в буфері GPU.
        static Mesh Cards(int count)
        {
            var v=new Vector3[count*4];var indices=new int[count*6];
            for(int i=0;i<count;i++)
            {
                int a=i*4,b=i*6;
                v[a]=new Vector3(-1,-1,i); v[a+1]=new Vector3(1,-1,i);
                v[a+2]=new Vector3(1,1,i); v[a+3]=new Vector3(-1,1,i);
                indices[b]=a;indices[b+1]=a+1;indices[b+2]=a+2;
                indices[b+3]=a;indices[b+4]=a+2;indices[b+5]=a+3;
            }
            return new Mesh { name="Atmosphere", vertices=v,triangles=indices,
                bounds=new Bounds(Vector3.zero,Vector3.one*240) };
        }

        MeshRenderer Batch(Material material,Mesh mesh)
        {
            var obj=new GameObject(material.name){hideFlags=HideFlags.DontSave,layer=1};
            obj.transform.SetParent(transform,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.enabled=false;
            return renderer;
        }

        void OnEnable()
        {
            _view=GetComponent<UnityEngine.Camera>();
            _groundBlock=new MaterialPropertyBlock();
            _particles=new MaterialPropertyBlock();
            _asphalt.Clear();
            if(_roads!=null)_asphalt.UnionWith(_roads);
            _wet=-1;
            if(!SystemInfo.supportsComputeShaders || !_aerosol || !_shaft)return;
            _buffer=new GraphicsBuffer(GraphicsBuffer.Target.Structured,Capacity*3,16);
            _changed=true;
            _particles.SetBuffer("_Spawn",_buffer);
            _sprayMesh=Cards(Capacity+RainCards);
            _spotMesh=Cards(1);
            _spray=Batch(_aerosol,_sprayMesh);
            for(int i=0;i<_lights.Length;i++)
            {
                var obj=new GameObject("Field spot"){hideFlags=HideFlags.DontSave};
                var light=obj.AddComponent<Light>();
                light.enabled=false;light.type=LightType.Spot;light.shadows=LightShadows.None;
                _lights[i]=light;
                _cones[i]=new MaterialPropertyBlock();
                _shafts[i]=Batch(_shaft,_spotMesh);
            }
        }

        void OnDisable()
        {
            _buffer?.Dispose();_buffer=null;
            foreach(var spot in _lights)if(spot)Destroy(spot.gameObject);
            foreach(var shaft in _shafts)if(shaft)Destroy(shaft.gameObject);
            if(_spray)Destroy(_spray.gameObject);
            if(_sprayMesh)Destroy(_sprayMesh);
            if(_spotMesh)Destroy(_spotMesh);
            if(_soil)_soil.SetPropertyBlock(null);
        }

        bool Visible(Vector3 p)
        {
            if((p-transform.position).sqrMagnitude>10000 || !FogOfWar.CanSee(LocalPlayerContext.LocalTeam,p))return false;
            var at=_view.WorldToViewportPoint(p);
            return at.z>0 && at.x>-.07f && at.x<1.07f && at.y>-.07f && at.y<1.07f;
        }

        // Кільцевий буфер обмежує пам'ять навіть для одночасних влучань.
        void Emit(Vector3 p,float scale,int count,bool impact)
        {
            bool paved=_asphalt.Contains(new Vector2Int(Mathf.RoundToInt(p.x/12),Mathf.RoundToInt(p.z/12)));
            float wet=_weather.Strength;
            if(paved && !impact){scale*=.55f;count=Mathf.Max(1,count/2);}
            var tint=Color.Lerp(paved?new Color(.34f,.34f,.32f):new Color(.54f,.37f,.19f),
                new Color(.52f,.71f,.83f),wet);
            float born=Time.timeSinceLevelLoad;
            for(int i=0;i<count;i++)
            {
                int j=_write*3;
                _seeds[j]=new Vector4(p.x,p.y+.12f,p.z,born);
                _seeds[j+1]=new Vector4(scale,impact?1:0,wet,paved?1:0);
                _seeds[j+2]=tint;
                _write=(_write+1)%Capacity;
            }
#if UNITY_EDITOR
            Emitted+=count;
#endif
            _changed=true;
            _till=born+2.1f;
        }

        public void GroundHit(Vector3 p,float scale)
        {
            if(_buffer==null)return;
            if(Visible(p))Emit(p,Mathf.Clamp(scale,.45f,1.7f),_quality>0?48:18,true);
        }

        void Consider(Vector3 p,Vector3 dir,int budget,Transform vehicle=null)
        {
            if(!Visible(p))return;
            float score=(p-transform.position).sqrMagnitude;
            if(score>3600)return;
            int slot=0;
            for(int i=1;i<budget;i++)if(_scores[i]>_scores[slot])slot=i;
            if(score>=_scores[slot])return;
            _scores[slot]=score;_origins[slot]=p;_directions[slot]=dir;
            _vehicles[slot]=vehicle;
        }

        void SampleScene()
        {
            _quality=QualitySettings.GetQualityLevel();
            int budget=_quality>0?6:3;
            for(int i=0;i<budget;i++)_scores[i]=float.MaxValue;
            foreach(var p in _poles)Consider(p,Vector3.down,budget);
            var units=UnitCombat.All;
            int count=Mathf.Min(units.Count,_quality>0?120:60);
            for(int i=0;i<count;i++)
            {
                if(_cursor>=units.Count)_cursor=0;
                var u=units[_cursor++];
                if(!u || u.IsDead || !u.isActiveAndEnabled || !u.UnitData)continue;
                var tr=u.transform;var p=tr.position;
                if(!Visible(p))continue;
                bool foot=u.UnitData.IsInfantry;
                if(!foot && u.TryGetComponent<NavMeshVehicleMotor>(out _))
                    Consider(tr.TransformPoint(0,.95f,2.36f),(tr.forward-Vector3.up*.21f).normalized,budget,tr);
                var agent=u.Navigation;
                if(!agent || !agent.isActiveAndEnabled || !agent.isOnNavMesh || agent.velocity.sqrMagnitude<.7f)continue;
                if(foot)Emit(p-tr.forward*.23f,.19f,1,false);
                else
                {
                    var back=p-tr.forward*1.72f;
                    Emit(back+tr.right*1.08f,.54f,4,false);
                    Emit(back-tr.right*1.08f,.54f,4,false);
                }
            }
#if UNITY_EDITOR
            LightCount=0;
#endif
            for(int i=0;i<_lights.Length;i++)
            {
                var spot=_lights[i];
                spot.enabled=i<budget && _scores[i]<float.MaxValue;
                if(!spot.enabled)continue;
#if UNITY_EDITOR
                LightCount++;
#endif
                bool pole=_directions[i].y<-.9f;
                if(pole)spot.transform.SetPositionAndRotation(_origins[i],Quaternion.LookRotation(Vector3.down,Vector3.forward));
                spot.range=pole?8:12;
                spot.spotAngle=pole?76:29;
                spot.innerSpotAngle=spot.spotAngle*.6f;
                spot.color=pole?new Color(1,.75f,.43f):new Color(.73f,.88f,1);
                spot.intensity=(pole?16:25)*(1+_weather.Strength);
            }
        }

        void LateUpdate()
        {
            if(!_soil || !_weather)return;
            float wet=_weather.Strength;
            if(!Mathf.Approximately(_wet,wet))
            {
                _groundBlock.SetFloat("_Smoothness",.12f+.53f*wet);
                _groundBlock.SetColor("_BaseColor",Color.white*(1-.29f*wet));
                _soil.SetPropertyBlock(_groundBlock);
                _wet=wet;
            }
            if(_buffer==null)return;
            if(Time.time>=_next)
            {
                SampleScene(); _next=Time.time+(_quality>0?.085f:.14f);
            }
            if(_changed){_buffer.SetData(_seeds);_changed=false;}
            var bounds=GroundBounds;
            if(!_visibility && FogOfWar.Active && FogOfWar.Active.TryGetComponent<Renderer>(out var fog))
            {
                _visibility=fog.sharedMaterial.mainTexture;
                // Змінюється лише геометрія відображення, сітка видимості лишається авторитетною.
                if(_fogSurface && fog.TryGetComponent<MeshFilter>(out var filter))filter.sharedMesh=_fogSurface;
            }
            _particles.SetTexture("_Vision",_visibility?_visibility:Texture2D.blackTexture);
            _particles.SetVector("_Field",new Vector4(bounds.min.x,bounds.min.z,1/bounds.size.x,1/bounds.size.z));
            _particles.SetFloat("_Masked",_visibility?1:0);
            _particles.SetFloat("_Clock",Time.timeSinceLevelLoad);
            _particles.SetFloat("_Rain",wet);
            _particles.SetFloat("_RainCount",_quality>0?RainCards:360);
            // Світовий об'єм дощу прив'язаний до області, яку бачить камера.
            float groundY=bounds.center.y;
            float height=Mathf.Max(10,transform.position.y-groundY);
            float distance=height/Mathf.Max(.2f,-transform.forward.y);
            Vector3 focus=transform.position+transform.forward*distance;
            float extent=Mathf.Clamp(distance*Mathf.Tan(_view.fieldOfView*Mathf.Deg2Rad*.5f)*Mathf.Max(1,_view.aspect)*1.35f,16,180);
            _particles.SetVector("_RainOrigin",new Vector4(focus.x,groundY,focus.z,extent));
            _particles.SetFloat("_RainHeight",Mathf.Max(19,height*1.32f));
            _spray.enabled=Time.timeSinceLevelLoad<_till || wet>.0001f;
            if(_spray.enabled)_spray.SetPropertyBlock(_particles);
            for(int i=0;i<_lights.Length;i++)
            {
                var spot=_lights[i];
                if(spot.enabled && _directions[i].y>-.9f)
                {
                    var vehicle=_vehicles[i];
                    if(!vehicle || !vehicle.gameObject.activeInHierarchy || !FogOfWar.CanSee(LocalPlayerContext.LocalTeam,vehicle.position))
                        spot.enabled=false;
                    else
                    {
                        _origins[i]=vehicle.TransformPoint(0,.95f,2.36f);
                        _directions[i]=(vehicle.forward-Vector3.up*.21f).normalized;
                        spot.transform.SetPositionAndRotation(_origins[i],Quaternion.LookRotation(_directions[i]));
                    }
                }
                _shafts[i].enabled=spot.enabled && FogOfWar.CanSee(LocalPlayerContext.LocalTeam,_origins[i]);
                if(!_shafts[i].enabled){spot.enabled=false;continue;}
                var props=_cones[i];
                props.SetVector("_Origin",_origins[i]);
                props.SetVector("_Axis",_directions[i]);
                props.SetFloat("_Range",spot.range);
                props.SetFloat("_Spread",Mathf.Tan(spot.spotAngle*Mathf.Deg2Rad*.5f));
                props.SetColor("_Beam",spot.color*(.11f+.21f*wet));
                _shafts[i].SetPropertyBlock(props);
            }
        }
    }
}
