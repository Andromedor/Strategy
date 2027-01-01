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
        const int Capacity=768, ImpactCapacity=256, AmbientCapacity=Capacity-ImpactCapacity, MaxRainDrops=8192;
        const float RainCellSize=3f, RainCeiling=19f;
        readonly HashSet<Vector2Int> _asphalt=new();
        private static FieldEffects _active;
        public static bool IsPaved(Vector3 point) => RoadNetworkNavigation.IsPaved(point) || _active &&
            _active._asphalt.Contains(new Vector2Int(Mathf.RoundToInt(point.x / 12), Mathf.RoundToInt(point.z / 12)));

        public static void EmitCollapseDust(Vector3 point, float scale)
        {
            if (_active) _active.GroundHit(point, scale);
        }

        public static void EmitBuildingSmoke(Vector3 point, float scale)
        {
            if (_active && _active._buffer != null && _active.Visible(point))
                _active.EmitSmoke(point, Mathf.Clamp(scale, .25f, 2f), 3, false);
        }
        readonly Vector4[] _seeds=new Vector4[Capacity*3];
        readonly Light[] _lights=new Light[6];
        readonly float[] _scores=new float[6];
        readonly Vector3[] _origins=new Vector3[6], _directions=new Vector3[6];
        readonly Transform[] _vehicles=new Transform[6];
        MaterialPropertyBlock _groundBlock, _particles, _rainParticles;
        readonly MaterialPropertyBlock[] _cones=new MaterialPropertyBlock[6];
        readonly MeshRenderer[] _shafts=new MeshRenderer[6];
        Mesh _sprayMesh, _spotMesh, _rainMesh;
        MeshRenderer _spray, _worldRain;
        GraphicsBuffer _buffer;
        UnityEngine.Camera _view;
        Texture _visibility;
        float _next, _till, _wet=-1;
        int _ambientWrite, _impactWrite, _cursor, _quality, _groundMask, _ambientScan;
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
        static Mesh Cards(int count,int first=0)
        {
            var v=new Vector3[count*4];var indices=new int[count*6];
            for(int i=0;i<count;i++)
            {
                int a=i*4,b=i*6;
                v[a]=new Vector3(-1,-1,i+first); v[a+1]=new Vector3(1,-1,i+first);
                v[a+2]=new Vector3(1,1,i+first); v[a+3]=new Vector3(-1,1,i+first);
                indices[b]=a;indices[b+1]=a+1;indices[b+2]=a+2;
                indices[b+3]=a;indices[b+4]=a+2;indices[b+5]=a+3;
            }
            return new Mesh { name="Atmosphere", indexFormat=v.Length>65535?IndexFormat.UInt32:IndexFormat.UInt16, vertices=v,triangles=indices,
                bounds=new Bounds(Vector3.zero,Vector3.one*240) };
        }

        MeshRenderer Batch(Material material,Mesh mesh,bool worldSpace=false)
        {
            var obj=new GameObject(worldSpace?"WorldRain":material.name){hideFlags=HideFlags.DontSave,layer=1};
            if(worldSpace)
            {
                if(obj.scene!=gameObject.scene && gameObject.scene.isLoaded)
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj,gameObject.scene);
            }
            else obj.transform.SetParent(transform,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.enabled=false;
            return renderer;
        }

        // Дощ займає сталий об'єм карти. Камера не визначає ані його позиції, ані розміру.
        void CreateWorldRain()
        {
            if(!_soil)return;
            Bounds ground=GroundBounds;
            Bounds field=ground;
            if(PlayableMapBounds.TryGetBounds(out Bounds playable))field=playable;
            float cell=Mathf.Max(RainCellSize,Mathf.Sqrt(field.size.x*field.size.z/MaxRainDrops));
            int columns=Mathf.Max(1,Mathf.CeilToInt(field.size.x/cell));
            int rows=Mathf.Max(1,Mathf.CeilToInt(field.size.z/cell));
            while(columns*rows>MaxRainDrops)
            {
                cell*=1.025f;
                columns=Mathf.Max(1,Mathf.CeilToInt(field.size.x/cell));
                rows=Mathf.Max(1,Mathf.CeilToInt(field.size.z/cell));
            }

            // Дві взаємно перпендикулярні вузькі стрічки на краплю, а не спрайт-площина до камери.
            _rainMesh=Cards(columns*rows*2,Capacity);
            _rainMesh.name="World rain streaks";
            float bottom=ground.min.y-.35f, top=ground.max.y+RainCeiling;
            var volume=new Bounds();
            volume.SetMinMax(new Vector3(field.min.x-8,bottom-1,field.min.z-8),
                new Vector3(field.min.x+columns*cell+8,top+1,field.min.z+rows*cell+8));
            _rainMesh.bounds=new Bounds(Vector3.zero,volume.size);
            _worldRain=Batch(_aerosol,_rainMesh,true);
            _worldRain.transform.position=volume.center;
            _rainParticles=new MaterialPropertyBlock();
            _rainParticles.SetBuffer("_Spawn",_buffer);
            _rainParticles.SetVector("_RainGrid",new Vector4(field.min.x,field.min.z,cell,columns));
            _rainParticles.SetVector("_RainLayer",new Vector4(bottom,top-bottom,0,0));
        }

        void OnEnable()
        {
            _view=GetComponent<UnityEngine.Camera>();
            _active=this;
            _groundBlock=new MaterialPropertyBlock();
            _particles=new MaterialPropertyBlock();
            _asphalt.Clear();
            if(_roads!=null)_asphalt.UnionWith(_roads);
            _wet=-1;
            // Деякі мобільні GPU мають compute, але не дозволяють читати буфер у вершинному шейдері.
            if (!SystemInfo.supportsComputeShaders || SystemInfo.maxComputeBufferInputsVertex < 1 ||
                !_aerosol || !_aerosol.shader.isSupported || !_shaft || !_shaft.shader.isSupported) return;
            _groundMask = LayerMask.GetMask("Ground");
            _buffer=new GraphicsBuffer(GraphicsBuffer.Target.Structured,Capacity*3,16);
            _changed=true;
            _particles.SetBuffer("_Spawn",_buffer);
            _sprayMesh=Cards(Capacity);
            _spotMesh=Cards(1);
            _spray=Batch(_aerosol,_sprayMesh);
            CreateWorldRain();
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
            if (_active == this) _active = null;
            _buffer?.Dispose();_buffer=null;
            foreach(var spot in _lights)if(spot)Destroy(spot.gameObject);
            foreach(var shaft in _shafts)if(shaft)Destroy(shaft.gameObject);
            if(_spray)Destroy(_spray.gameObject);
            if(_sprayMesh)Destroy(_sprayMesh);
            if(_worldRain){_worldRain.enabled=false;Destroy(_worldRain.gameObject);}
            if(_rainMesh)Destroy(_rainMesh);
            if(_spotMesh)Destroy(_spotMesh);
            if(_soil)_soil.SetPropertyBlock(null);
        }

        bool InView(Vector3 p,float range,float margin)
        {
            if((p-transform.position).sqrMagnitude>range*range)return false;
            var at=_view.WorldToViewportPoint(p);
            return at.z>0 && at.x>=-margin && at.x<=1+margin && at.y>=-margin && at.y<=1+margin;
        }

        bool Visible(Vector3 p) => InView(p,100f,.07f) && FogOfWar.CanSee(LocalPlayerContext.LocalTeam,p);

        // Пил рухомої техніки не може витіснити частинки щойно здійсненого вибуху.
        private int NextSeed(bool impact)
        {
            if (impact)
            {
                int index=AmbientCapacity+_impactWrite;
                _impactWrite=(_impactWrite+1)%ImpactCapacity;
                return index*3;
            }
            int ambient=_ambientWrite;
            _ambientWrite=(_ambientWrite+1)%AmbientCapacity;
            return ambient*3;
        }

        // Кільцевий буфер обмежує пам'ять навіть для одночасних влучань.
        int Emit(Vector3 p,float scale,int count,bool impact)
        {
            if(count<=0)return 0;
            bool paved=IsPaved(p);
            float wet=_weather.Strength;
            if(paved && !impact){scale*=.55f;count=Mathf.Max(1,count/2);}
            // Сухий ґрунт піднімає теплий пил; бруківка майже не пилить,
            // вологий ґрунт дає коротку темнішу бризку замість білої хмари.
            float grass=Mathf.PerlinNoise((p.x+187)*.062f,(p.z+305)*.062f);
            var soil=Color.Lerp(new Color(.52f,.34f,.18f),new Color(.38f,.42f,.25f),grass);
            var tint=Color.Lerp(paved?new Color(.34f,.34f,.32f):soil,
                paved?new Color(.41f,.51f,.57f):new Color(.31f,.25f,.18f),wet);
            float born=Time.timeSinceLevelLoad;
            for(int i=0;i<count;i++)
            {
                int j=NextSeed(impact);
                _seeds[j]=new Vector4(p.x,p.y+.12f,p.z,born);
                _seeds[j+1]=new Vector4(scale,impact?1:0,wet,paved?1:0);
                _seeds[j+2]=tint;
            }
#if UNITY_EDITOR
            Emitted+=count;
#endif
            _changed=true;
            _till=Mathf.Max(_till,born+2.1f);
            return count;
        }

        // Вихлоп і дим будівель використовують лише атмосферну частину GPU-буфера.
        private int EmitSmoke(Vector3 point,float scale,int count,bool engine)
        {
            if(count<=0)return 0;
            float born = Time.timeSinceLevelLoad;
            for (int i=0;i<count;i++)
            {
                int j = NextSeed(false);
                _seeds[j]=new Vector4(point.x,point.y,point.z,born);
                _seeds[j+1]=new Vector4(scale,engine?2f:3f,0,0);
                _seeds[j+2]=engine?new Color(.37f,.36f,.34f,.24f):new Color(.19f,.18f,.16f,.38f);
            }
            _changed=true;
            _till=Mathf.Max(_till,born+3.2f);
            return count;
        }

        public void GroundHit(Vector3 p,float scale)
        {
            if(_buffer==null || !_weather)return;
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
            int remaining=_quality>0?36:24;
            float ambientDistance=_quality>0?80f:68f;
            int resume=-1;
            _ambientScan=(_ambientScan+1)%40;
            for(int i=0;i<count;i++)
            {
                if(_cursor>=units.Count)_cursor=0;
                int unitIndex=_cursor++;
                var u=units[unitIndex];
                if(!u || u.IsDead || !u.isActiveAndEnabled || !u.UnitData)continue;
                var tr=u.transform;var p=tr.position;
                if(!Visible(p))continue;
                bool foot=u.UnitData.IsInfantry;
                NavMeshVehicleMotor motor=null;
                if(!foot && u.TryGetComponent(out motor))
                    Consider(tr.TransformPoint(0,.95f,2.36f),(tr.forward-Vector3.up*.21f).normalized,budget,tr);
                // Далі лише атмосфера в межах реального кадру і дальності деталізації.
                if(remaining<=0 || !InView(p,ambientDistance,0))continue;

                var agent=u.Navigation;
                bool moving=agent && agent.isActiveAndEnabled && agent.isOnNavMesh && agent.velocity.sqrMagnitude>=.7f;
                TankTrackAnimator tracks=null;
                if(!foot)u.TryGetComponent(out tracks);
                float halfWidth=tracks?tracks.TrackHalfWidth:1.08f;
                float rear=tracks?tracks.MarkRearOffset:1.35f;
                if(!foot && !tracks && moving && u.TryGetComponent<WheeledVehicleAnimator>(out var wheels) &&
                   wheels.TryGetMarkGeometry(out float wheelOffset,out float rearAxle,out _))
                {
                    halfWidth=wheelOffset;rear=rearAxle;
                }

                if(moving && foot)
                    remaining-=Emit(p-tr.forward*.23f,.19f,1,false);
                else if(moving)
                {
                    Vector3 back=p-tr.forward*rear;
                    float strength=Mathf.InverseLerp(.7f,6f,agent.velocity.magnitude);
                    float scale=Mathf.Lerp(.24f,.58f,strength);
                    int dust=Mathf.Max(1,Mathf.RoundToInt(Mathf.Lerp(1,_quality>0?4:2,strength)));
                    Vector3 left=back+tr.right*halfWidth,right=back-tr.right*halfWidth;
                    if(remaining>0 && Physics.Raycast(left+Vector3.up*2f,Vector3.down,out var leftHit,5f,_groundMask,QueryTriggerInteraction.Ignore))
                        remaining-=Emit(leftHit.point,scale,Mathf.Min(dust,remaining),false);
                    if(remaining>0 && Physics.Raycast(right+Vector3.up*2f,Vector3.down,out var rightHit,5f,_groundMask,QueryTriggerInteraction.Ignore))
                        remaining-=Emit(rightHit.point,scale,Mathf.Min(dust,remaining),false);
                }

                // На холостому ходу дим подається фазами, тільки рухомі мотори — кожну вибірку.
                if(remaining>0 && motor)
                {
                    float speed=motor.CurrentVelocity.magnitude;
                    bool running=speed>.7f || moving;
                    if(running || (unitIndex+_ambientScan)%(_quality>0?8:5)==0)
                    {
                        int exhaust=Mathf.Min(remaining,running && _quality>0?2:1);
                        remaining-=EmitSmoke(tr.TransformPoint(0,.85f,-rear-.35f),
                            Mathf.Lerp(.22f,.52f,Mathf.InverseLerp(0,6,speed)),exhaust,true);
                    }
                }
                if(remaining==0 && resume<0)resume=_cursor;
            }
            // Коли бюджет витрачено, наступний прохід починається з іншої групи,
            // навіть якщо цей прохід продовжив пошук найближчих фар.
            if(resume>=0)_cursor=resume;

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
            bool depth=_view.TryGetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(out var cameraData)
                && cameraData.requiresDepthTexture;
            _particles.SetFloat("_UseSoftDepth",depth?1:0);
            _spray.enabled=Time.timeSinceLevelLoad<_till;
            if(_spray.enabled)_spray.SetPropertyBlock(_particles);
            if(_worldRain)
            {
                _worldRain.enabled=wet>.0001f;
                if(_worldRain.enabled)
                {
                    _rainParticles.SetFloat("_Clock",Time.timeSinceLevelLoad);
                    _rainParticles.SetFloat("_Rain",wet);
                    _rainParticles.SetFloat("_RainDensity",_quality>0?1f:.62f);
                    _worldRain.SetPropertyBlock(_rainParticles);
                }
            }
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
