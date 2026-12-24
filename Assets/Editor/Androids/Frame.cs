using UnityEditor;
using UnityEngine;
using static Strategy.Art.Editor.Enamel;

namespace Strategy.Art.Editor
{
    internal sealed class Frame
    {
        public const string Art = "Assets/Art/Androids";
        public readonly Transform Root;
        private readonly string _prefix;
        private readonly Material _surface;
        public bool Infantry { get; set; }

        public Frame(Transform parent, string prefix, Material surface, string name = "Frame")
        {
            Root = Child(parent,name,Vector3.zero);
            _prefix = prefix;
            _surface = surface;
        }

        public static Transform Child(Transform parent, string name, Vector3 position)
        {
            Transform item = new GameObject(name).transform;
            item.SetParent(parent,false);
            item.localPosition=position;
            item.gameObject.layer=parent.gameObject.layer;
            return item;
        }

        public Transform Part(string name, Vector3 position, PanelMesh panels, Transform parent=null)
        {
            string key=_prefix+"_"+name;
            string path=Art+"/Meshes/"+key+".asset";
            Mesh mesh=panels.Finish(key, Infantry);
            Mesh existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(existing==null) AssetDatabase.CreateAsset(mesh,path);
            else
            {
                EditorUtility.CopySerialized(mesh,existing);
                Object.DestroyImmediate(mesh);
                mesh=existing;
            }
            Transform part=Child(parent!=null?parent:Root,name,position);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterial=_surface;
            return part;
        }

        public static void Crest(PanelMesh p,Vector3 center,float size)
        {
            p.Plate(Gold,center,V(.32f,.024f,.32f)*size,.01f,yaw:45);
            p.Plate(Ink,center+Vector3.up*.018f*size,V(.19f,.022f,.19f)*size,.01f,yaw:45);
            foreach(int s in Sides)
                for(int i=0;i<3;i++)
                    p.Plate(i==0?Ivory:Gold,center+V(s*(.43f-.04f*i),0,.12f-.136f*i)*size,
                        V(.51f-.1f*i,.021f,.08f)*size,.01f,yaw:-s*24);
        }

        public static void Vent(PanelMesh p,Vector3 center,float width,float length,int fins)
        {
            p.Plate(Black,center,V(width,.055f,length),.055f);
            for(int i=0;i<fins;i++)
                p.Plate(i%4==0?Steel:Slate,center+V(0,.037f,((i+.5f)/fins-.5f)*length),
                    V(width*.88f,.05f,length*.58f/fins),.012f,pitch:15);
        }

        public static void Turbine(PanelMesh p,Vector3 center,float radius)
        {
            p.Beam(Black,center-Vector3.up*.08f,center,radius,sides:24);
            p.Arc(Steel,center,radius,radius*.13f,.12f);
            p.Arc(Gold,center+V(0,.064f,0),radius*.99f,radius*.025f,.012f);
            for(int i=0;i<12;i++)
            {
                float angle=i*30;
                p.Plate(Slate,center+Quaternion.Euler(0,angle,0)*V(0,.024f,radius*.5f),
                    V(.16f,.05f,.58f)*radius,.04f,yaw:angle+21,roll:12);
            }
            p.Beam(Gold,center,center+V(0,.1f,0),radius*.24f,radius*.17f);
        }
    }
}
