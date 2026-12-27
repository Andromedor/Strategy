using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Strategy.Art.Editor
{
    internal static class Enamel
    {
        public static readonly Color32 Ink = new(39,42,45,255), Black = new(16,17,20,255),
            Slate = new(70,74,73,255), Steel = new(100,104,104,170), Silver = new(163,163,155,170),
            Ivory = new(119,121,112,255), Ceramic = new(89,95,90,255), Gold = new(160,133,91,170),
            Bronze = new(114,85,64,170), Team = new(255,255,255,0), Ice = new(124,170,171,90),
            Amber = new(184,98,47,90), Glass = new(30,44,48,170), Chalk = new(199,193,170,255);
        public static Vector3 V(float x,float y,float z) => new(x,y,z);
        public static readonly int[] Sides = { -1,1 };
    }

    internal sealed class PanelMesh
    {
        private readonly List<Vector3> points = new();
        private readonly List<Color32> colors = new();
        private readonly List<int> triangles = new();
        private readonly List<Vector4> edges = new();
        private readonly List<(int first,int last,float pin,float tip,float kind)> cloth = new();
        // Тільки редакторський генератор тимчасово обирає рівень геометрії.
        internal static int BuildDetail { get; set; }
        internal static int CountForDetail(int count, int minimum) =>
            BuildDetail == 0 ? count : Min(count, Max(minimum, RoundToInt(count * (BuildDetail == 1 ? .62f : .36f))));

        internal void MarkCloth(int first,float pin,float tip,float kind=1f)
            => cloth.Add((first, points.Count, pin, tip, kind));
        private readonly List<(int housing, int rotor, int end, Vector3 center, float speed)> fans = new();

        public int VertexCount => points.Count;
        public bool HasFans => fans.Count > 0;

        public void MarkFan(int housing, int rotor, Vector3 center, float rpm) =>
            fans.Add((housing, rotor, points.Count, center, rpm * PI / 30f));

        private void Face(Color32 color, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
        {
            int n = points.Count;
            float u=Vector3.Distance(a,b), v=Vector3.Distance(b,c);
            edges.Add(new(0,0,u,v)); edges.Add(new(u,0,u,v)); edges.Add(new(u,v,u,v));
            points.Add(a); points.Add(b); points.Add(c);
            colors.Add(color); colors.Add(color); colors.Add(color);
            triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
            if (!d.HasValue) return;
            edges.Add(new(0,v,u,v));
            points.Add(d.Value); colors.Add(color);
            triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
        }

        // Перерізи йдуть знизу вгору. Окремі вершини на гранях зберігають гострі ребра.
        private void Loft(Color32 color, Vector3[] low, Vector3[] high, bool bottom, bool top)
        {
            int count = low.Length;
            for (int i=0; i<count; i++)
            {
                int j = (i+1)%count;
                Face(color,low[i],high[i],high[j],low[j]);
                if (i==0 || j==0) continue;
                if (bottom) Face(color,low[0],low[i],low[j]);
                if (top) Face(color,high[0],high[j],high[i]);
            }
        }

        public void Plate(Color32 color, Vector3 center, Vector3 size, float cut=.12f, float taper=1,
            float pitch=0, float yaw=0, float roll=0, float sweep=0)
        {
            Quaternion rotation = Quaternion.Euler(pitch,yaw,roll);
            float x=size.x*.5f, y=size.y*.5f, z=size.z*.5f, c=Min(cut,Min(x,z)*.94f);
            Vector3[] Ring(float h,float k,float offset)
            {
                Vector3 P(float u,float v) => center+rotation*new Vector3(u*k,h,v*k+offset);
                return new[]{P(-x+c,-z),P(x-c,-z),P(x,-z+c),P(x,z-c),P(x-c,z),P(-x+c,z),P(-x,z-c),P(-x,-z+c)};
            }
            float bevel = BuildDetail >= 2 ? 0f : Min(.036f,Min(y*.32f,c*.45f));
            if (bevel < .012f)
            {
                Loft(color,Ring(-y,1,0),Ring(y,taper,sweep),true,true);
                return;
            }
            var shoulder = Ring(y-bevel,taper,sweep);
            Loft(color,Ring(-y,1,0),shoulder,true,false);
            Loft(color,shoulder,Ring(y,taper*(1-bevel/Min(x,z)),sweep),false,true);
        }

        public void Beam(Color32 color,Vector3 a,Vector3 b,float radius,float end=-1,int sides=10)
        {
            sides=CountForDetail(sides,5);
            Vector3 axis=b-a;
            Quaternion q=Quaternion.FromToRotation(Vector3.up,axis.normalized);
            Vector3[] low=new Vector3[sides], high=new Vector3[sides];
            for (int i=0;i<sides;i++)
            {
                float angle=2*PI*i/sides;
                Vector3 d=q*new Vector3(Cos(angle),0,Sin(angle));
                low[i]=a+radius*d;
                high[i]=b+(end<0?radius:end)*d;
            }
            Loft(color,low,high,true,true);
        }

        public void Arc(Color32 color, Vector3 center, float radius, float width, float height,
            float start=0, float sweep=360, float tilt=0, int count=32)
        {
            count=CountForDetail(count,5);
            Quaternion q=Quaternion.Euler(tilt,0,0);
            Vector3 P(float a,float r,float y) => center+q*new Vector3(Cos(a)*r,y,Sin(a)*r);
            float t=height*.5f, s=radius-width;
            for(int i=0;i<count;i++)
            {
                float a=Deg2Rad*(start+sweep*i/count), b=Deg2Rad*(start+sweep*(i+1)/count);
                var low=new[]{P(a,s,-t),P(a,radius,-t),P(b,radius,-t),P(b,s,-t)};
                var high=new[]{P(a,s,t),P(a,radius,t),P(b,radius,t),P(b,s,t)};
                for(int j=0;j<4;j++)
                {
                    if ((j==0 && i!=0) || (j==2 && i!=count-1)) continue;
                    int k=(j+1)%4;
                    Face(color,low[j],high[j],high[k],low[k]);
                }
                Face(color,low[0],low[1],low[2],low[3]);
                Face(color,high[3],high[2],high[1],high[0]);
            }
        }

        public void Spindle(Color32 color, int segments, params Vector4[] rings) =>
            Profile(color,segments,(i,a,p)=>p,rings);

        public void Profile(Color32 color, int segments, System.Func<int,float,Vector3,Vector3> edit, params Vector4[] rings)
        {
            segments=CountForDetail(segments,8);
            Vector3[] last=null;
            for(int i=0;i<rings.Length;i++)
            {
                Vector4 r=rings[i];
                var row=new Vector3[segments];
                for(int j=0;j<segments;j++)
                {
                    float a=2*PI*j/segments;
                    row[j]=edit(i,a,new Vector3(r.x*Cos(a),r.y,r.z*Sin(a)+r.w));
                }
                if(last!=null) Loft(color,last,row,i==1,i==rings.Length-1);
                last=row;
            }
        }

        public Mesh Finish(string name, bool person=false)
        {
            var mesh=new Mesh {name=name};
            if(points.Count>65535) mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(points);
            mesh.SetTriangles(triangles,0);
            mesh.SetColors(colors);
            mesh.SetUVs(2,edges);
            mesh.RecalculateNormals();
            if(person && !name.EndsWith("_Rifle")) Smooth(mesh);
            Bounds bounds=mesh.bounds;
            var dents=new List<Vector4>(points.Count);
            // Поле зминання однакове на стиках граней. Масштаб ушкоджень залежить від розмірів панелі.
            Vector4 Dent(Vector3 p)
            {
                var v=p-bounds.center;
                var e=bounds.extents;
                float x=v.x/Max(.01f,e.x), y=v.y/Max(.01f,e.y), z=v.z/Max(.01f,e.z);
                float scar=Clamp01(.46f+.35f*Sin(2*x-3*z)+.25f*Cos(4*z+3*y)+.18f*Sin(6*y-x));
                float k=scar*scar;
                return new Vector4(-v.x*k*.26f,-e.y*k*(y+1)*.27f,-v.z*k*.19f,scar);
            }
            foreach(var point in points) dents.Add(Dent(point));
            if(BuildDetail==0) BakeOcclusion(mesh,person,name.EndsWith("_Standard"));
            else
            {
                // Спрощена сітка не потребує повторного дорогого запікання дрібних швів.
                var ambient=new Vector2[points.Count];
                for(int i=0;i<ambient.Length;i++) ambient[i]=new Vector2(.06f,person?-1:0);
                mesh.uv2=ambient;
            }
            if(cloth.Count>0)
            {
                var weights=new Vector4[points.Count];
                foreach(var span in cloth)
                    for(int i=span.first;i<span.last;i++)
                    {
                        float inv=1f/Max(.01f, span.pin-span.tip);
                        weights[i]=new Vector4(Clamp01((span.pin-points[i].y)*inv),span.kind,inv,0);
                    }
                mesh.SetUVs(3, new List<Vector4>(weights));
                Bounds expanded=mesh.bounds;
                expanded.Expand(.2f);
                mesh.bounds=expanded;
            }
            if (HasFans)
            {
                var surface = new List<Vector4>(points.Count);
                mesh.GetUVs(1, surface);
                foreach (var fan in fans)
                {
                    // Під час пошкодження кільце й ротор зміщуються разом, і вісь не з'їжджає.
                    Vector4 delta = Dent(fan.center);
                    for (int i = fan.housing; i < fan.end; i++)
                    {
                        dents[i] = new Vector4(delta.x, delta.y, delta.z, dents[i].w);
                        // UV1.y: -1 для піхоти, 0 для металу, >0 для тканини, нижче -1 для ротора.
                        if (i >= fan.rotor)
                            surface[i] = new Vector4(surface[i].x, -1f - fan.speed, fan.center.x, fan.center.z);
                    }
                }
                mesh.SetUVs(1, surface);
            }
            mesh.SetUVs(0,dents);
            return mesh;
        }

        public void Blade(float guard,float length,bool pole)
        {
            Vector3[] Slice(float t)
            {
                float width=(pole?.139f:.061f)*Min(1,(1-t)*4.5f);
                Vector3 p=new(0,(pole?.161f:.12f)*t*t,guard+t*length);
                float r=Min(.014f,width*.39f);
                return new[]{p+new Vector3(0,-width*.57f,0),p+new Vector3(-r,-width*.34f,0),
                    p+new Vector3(-r,width*.32f,0),p+new Vector3(0,width*.43f,0),
                    p+new Vector3(r,width*.32f,0),p+new Vector3(r,-width*.34f,0)};
            }
            // Спільний переріз між сегментами зберігає суцільну кромку на вигині.
            var ring=Slice(0);
            for(int i=1;i<=24;i++)
            {
                var next=Slice(i/24f);
                for(int k=0;k<6;k++)
                {
                    int j=(k+1)%6;
                    Color32 colour=k==0||k==5 ? (pole?Enamel.Ice:Enamel.Silver) :
                        k==2||k==3 ? Enamel.Bronze : pole?Enamel.Slate:Enamel.Black;
                    Face(colour,ring[k],next[k],next[j],ring[j]);
                }
                ring=next;
            }
        }

        public void Lock(Color32 color,Vector3 a,Vector3 bend,Vector3 tip,float radius)
        {
            color.a=232;
            Vector3[] previous=null;
            Vector3 radial=Vector3.ProjectOnPlane(bend-a,Vector3.up).normalized;
            Vector3 across=Vector3.Cross(Vector3.up,radial);
            int slices=BuildDetail==0?7:BuildDetail==1?4:3, sides=BuildDetail==0?6:BuildDetail==1?4:3;
            for(int i=0;i<=slices;i++)
            {
                float t=(float)i/slices, u=1-t;
                Vector3 point=a*u*u+2*t*u*bend+t*t*tip;
                Vector3 tangent=Vector3.Lerp(bend-a,tip-bend,t).normalized;
                Vector3 normal=Vector3.Cross(tangent,across).normalized;
                Vector3 width=Vector3.Cross(normal,tangent);
                float r=radius*(.67f+.47f*Sin(PI*t))*(1-.99f*t*t*t);
                var ring=new Vector3[sides];
                for(int j=0;j<sides;j++)
                {
                    float angle=2*PI*j/sides;
                    ring[j]=point+r*(width*Cos(angle)-normal*Sin(angle)*.43f);
                }
                if(previous!=null)
                {
                    // Для волосся канал ребер зберігає координату вздовж пасма і напрям росту.
                    for(int j=0;j<sides;j++)
                    {
                        int k=(j+1)%sides;
                        Face(color,previous[j],ring[j],ring[k],previous[k]);
                        for(int v=0;v<4;v++)
                        {
                            float along=(v==1 || v==2)?t:t-1f/slices;
                            float acrossLock=j+(v>=2?1:0);
                            edges[edges.Count-4+v]=new Vector4(acrossLock,along,a.x*41+tip.y*13,0);
                        }
                    }
                }
                previous=ring;
            }
        }

        public void Tress(Color32 color, Vector3 a, Vector3 bend, Vector3 tip, float radius)
        {
            Vector3[] previous=null;
            Vector3 axis=Vector3.Cross((tip-a).normalized,Vector3.right).normalized;
            for(int i=0;i<=7;i++)
            {
                float t=i/7f, u=1-t;
                Vector3 point=a*u*u+2*t*u*bend+t*t*tip;
                Vector3 tangent=Vector3.Lerp(bend-a,tip-bend,t).normalized;
                Vector3 right=Vector3.Cross(axis,tangent).normalized;
                Vector3 depth=Vector3.Cross(tangent,right);
                float width=radius*(1-.97f*t*t*t);
                var ring=new Vector3[7];
                for(int j=0;j<ring.Length;j++)
                {
                    float angle=2*PI*j/ring.Length;
                    ring[j]=point+width*(right*Cos(angle)-depth*Sin(angle)*.83f);
                }
                if(previous!=null) Loft(color,previous,ring,i==1,i==7);
                previous=ring;
            }
        }

        public void Banner()
        {
            // Спільні координати швів і полотна утримують герб на складках під час вітру.
            Vector3 P(int x,int y)
            {
                float u=x/30f, v=y/10f;
                return new Vector3(.04f+3.46f*u,2.41f+2.06f*v-.25f*u*u,
                    .16f*Sin(10*u+v)*u);
            }
            for(int i=0;i<30;i++)
            for(int j=0;j<10;j++)
            {
                Vector3 a=P(i,j), b=P(i+1,j), c=P(i+1,j+1), d=P(i,j+1);
                Face(Enamel.Team,a,b,c,d);
                Face(Enamel.Team,d,c,b,a);
            }
        }

        // Затінення дрібних заглиблень запікається разом з геометрією без додаткових камер у матчі.
        private static void BakeOcclusion(Mesh mesh,bool person,bool standard)
        {
            const int samples=18;
            var probe=new GameObject("Bake") {hideFlags=HideFlags.HideAndDontSave};
            try
            {
                var surface=probe.AddComponent<MeshCollider>();
                surface.sharedMesh=mesh;
                float range=Clamp(mesh.bounds.size.magnitude*.16f,.08f,1.1f);
                var positions=mesh.vertices;
                var normals=mesh.normals;
                var result=new Vector2[positions.Length];
                var rays=new Vector3[samples];
                for(int i=0;i<samples;i++)
                {
                    float y=(i+.5f)/samples, r=Sqrt(1-y*y);
                    rays[i]=new Vector3(r*Cos(i*2.4f),y,r*Sin(i*2.4f));
                }
                for(int i=0;i<positions.Length;i++)
                {
                    var basis=Quaternion.FromToRotation(Vector3.up,normals[i]);
                    Vector3 origin=positions[i]+normals[i]*(range*.012f);
                    float shade=0;
                    foreach(var direction in rays)
                        if(surface.Raycast(new Ray(origin,basis*direction),out var hit,range))
                            shade+=1-hit.distance/range;
                    float flag=standard ? Clamp01(positions[i].x/3.5f) : 0;
                    result[i]=new Vector2(Clamp01(shade/samples),person?-1:flag);
                }
                mesh.uv2=result;
            }
            finally { Object.DestroyImmediate(probe); }
        }

        private void Smooth(Mesh mesh)
        {
            var normals=mesh.normals;
            var sum=new Dictionary<Vector3,Vector3>();
            for(int i=0;i<points.Count;i++)
            {
                sum.TryGetValue(points[i],out Vector3 n);
                sum[points[i]]=n+normals[i];
            }
            for(int i=0;i<points.Count;i++)
            {
                var n=sum[points[i]].normalized;
                if(Vector3.Dot(n,normals[i])>.55f) normals[i]=n;
            }
            mesh.normals=normals;
        }
    }
}
