using Strategy.Buildings;
using Strategy.Presentation;
using Strategy.Units;
using UnityEditor;
using UnityEngine;
using static Strategy.Art.Editor.Enamel;
using static Strategy.Art.Editor.Frame;

namespace Strategy.Art.Editor
{
    internal static class SupportFacilities
    {
        private static readonly Color32 Mint = new(116, 186, 156, 90);
        private static readonly Color32 MedicalPaint = new(128, 192, 168, 255);
        private static readonly Color32 Lens = new(53, 89, 104, 170);
        private static readonly Color32 Signal = new(108, 163, 188, 90);

        // Окремий прохід зберігає поточні параметри загонів, досліджень і посилання на центр у сценах.
        public static void RebuildFacilityArt()
        {
            foreach (var id in new[] { "MedicalCenter", "ResearchCenter" })
            {
                string path = "Assets/Prefabs/" + id + ".prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    FitModel(root, id, root.GetComponent<SupportCenter>().Medical);
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                    if (!saved) throw new System.InvalidOperationException(path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        public static void FitModel(GameObject root, string id, bool medical)
        {
            Transform frame = root.transform.Find("Frame");
            var standard = frame.Find("Standard");
            for (int i = frame.childCount - 1; i >= 0; i--)
                if (frame.GetChild(i) != standard) Object.DestroyImmediate(frame.GetChild(i).gameObject);

            var material = AndroidAssembly.Load<Material>(Frame.Art + "/Enamel.mat");
            Build(new Frame(id, material, frame), medical);
            if (!medical) BindDome(root, frame);
            // Запас над дахом для похилої камери, щоб смуга не перекривала купол і медичний хрест.
            root.transform.Find("BuildingHealthBar").localPosition = new Vector3(0, 8.32f, 0);
            var parts = frame.GetComponentsInChildren<MeshRenderer>(true);
            AndroidAssembly.Set(root.GetComponent<BuildingConstructionVisual>(), "_assemblyRenderers", parts);
            AndroidAssembly.Set(root.GetComponent<ArmourDamage>(), "_parts", parts);
            AndroidAssembly.Set(root.GetComponent<TeamLivery>(), "_panels", parts);
            foreach (var part in parts)
            {
                if (part.transform == standard) continue;
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                AssetDatabase.SaveAssetIfDirty(mesh);
                // Після CopySerialized буфер попередньої сітки може залишитись у кадрі іконки.
                mesh.UploadMeshData(false);
            }
        }

        private static void Build(Frame frame, bool medical)
        {
            Foundation(frame);
            Entrance(frame, medical);
            if (medical)
            {
                Wards(frame);
                LandingPad(frame);
            }
            else
            {
                foreach (int side in Sides) Laboratory(frame, side);
                Observatory(frame);
            }

            var standard = frame.Root.Find("Standard");
            standard.localPosition = medical ? V(3.44f, 3.51f, -1.46f) : V(3.44f, 3.92f, -1.46f);
        }

        private static void Foundation(Frame frame)
        {
            var p = new PanelMesh();
            p.Plate(Ink, V(0,.15f,0), V(9.85f,.29f,9.8f), .66f);
            p.Plate(Steel, V(0,.31f,0), V(9.66f,.11f,9.61f), .64f);
            p.Plate(Slate, V(0,.51f,-.21f), V(9.37f,.32f,8.66f), .75f, .96f);
            foreach (int s in Sides)
            {
                for (int j=0; j<8; j++)
                {
                    float z = -3.65f + j*1.04f;
                    p.Plate(Ink, V(4.57f*s,.48f,z), V(.49f,.26f,.91f), .09f);
                    p.Beam(Bronze, V(4.66f*s,.58f,z), V(4.66f*s,.65f,z), .074f, sides:6);
                }
                for (int j=0; j<5; j++)
                    p.Plate(j%2==0 ? Gold : Ink, V(s*(2.17f+j*.43f),.375f,4.46f),
                        V(.28f,.038f,.55f), .016f, yaw:24*s);
            }
            frame.Part("Foundation", Vector3.zero, p);
        }

        private static void Entrance(Frame frame, bool medical)
        {
            var p = new PanelMesh();
            p.Plate(Ink, V(0,1.36f,0), V(4.52f,2.72f,7.35f), .38f);
            p.Plate(Ceramic, V(0,1.74f,0), V(4.64f,1.95f,7.49f), .29f);
            p.Plate(Slate, V(0,2.71f,0), V(4.97f,.23f,7.58f), .29f);
            Vent(p, V(0,2.84f,-3.16f), 3.66f,.88f,5);
            for(int j=0; j<6; j++)
                p.Plate(Steel,V(0,.64f+j*.259f,-3.766f),V(3.12f,.129f,.119f),.045f,pitch:20);
            frame.Part("ServiceCore", V(0,.51f,-.38f), p);

            var portal = new PanelMesh();
            portal.Plate(Black, V(0,1.34f,0), V(3.48f,2.57f,.52f), .13f);
            foreach(int s in Sides)
            {
                portal.Plate(Slate,V(.68f*s,1.26f,.26f), V(1.32f,2.18f,.18f),.06f);
                portal.Plate(Glass,V(.68f*s,1.63f,.363f), V(1.17f,.53f,.074f),.028f);
                portal.Plate(Team,V(.68f*s,.74f,.36f), V(1.27f,.21f,.039f),.01f);
                portal.Plate(Steel,V(1.54f*s,1.3f,.46f), V(.34f,2.46f,.81f),.093f,.87f,sweep:-.22f);
                portal.Plate(Amber,V(1.54f*s,1.2f,.777f), V(.074f,1.46f,.065f),.016f,pitch:-6);
                portal.Plate(Ink,V(1.64f*s,.066f,.89f), V(.24f,.23f,1.58f),.043f);
            }
            portal.Plate(Ceramic,V(0,0,.88f),V(3.21f,.16f,1.47f),.055f,pitch:8);
            for(int i=0;i<8;i++)
                portal.Plate(Ink,V(0,.157f-i*.021f,.46f+i*.151f),V(2.72f,.024f,.056f),.01f);
            portal.Plate(Ink,V(0,2.69f,.49f),V(3.94f,.43f,1.91f),.25f);
            portal.Plate(Team,V(0,2.96f,.49f),V(3.64f,.14f,1.71f),.24f);
            portal.Plate(medical ? Mint : Signal,V(0,2.64f,1.456f),V(2.98f,.088f,.059f),.014f);
            foreach(int s in Sides)
            {
                for(int i=0;i<2;i++)
                    portal.Plate(Chalk,V(.42f*s,3.046f,.38f+.41f*i),V(.96f,.03f,.16f),.03f,yaw:-s*20);
                portal.Plate(Slate,V(1.39f*s,3.045f,.49f),V(.31f,.08f,1.46f),.04f);
            }
            frame.Part("Airlock",V(0,.45f,3.26f),portal);
        }

        public static void Wards(Frame frame)
        {
            foreach (int side in Sides) Ward(frame, side);
        }

        private static void Ward(Frame frame, int s)
        {
            var p = new PanelMesh();
            p.Plate(Ink,V(0,1.28f,0),V(2.46f,2.63f,8.13f),.34f);
            p.Plate(Ivory,V(0,1.29f,0),V(2.52f,2.26f,8.26f),.41f,.94f);
            p.Plate(Team,V(0,.59f,0),V(2.57f,.36f,8.31f),.39f);
            for(int j=0;j<5;j++)
            {
                float z = -3.02f + 1.51f*j;
                p.Plate(Ink,V(1.23f*s,1.63f,z),V(.15f,1.11f,1.44f),.045f);
                p.Plate(Glass,V(1.31f*s,1.66f,z),V(.037f,.76f,1.21f),.014f);
                p.Plate(Mint,V(1.345f*s,1.97f,z),V(.039f,.054f,.91f),.012f);
                p.Plate(Steel,V(1.267f*s,1.35f,z-.71f),V(.27f,2.67f,.118f),.032f,roll:3*s);
            }
            p.Plate(Ink,V(0,1.52f,4.12f),V(1.69f,1.55f,.15f),.064f);
            p.Plate(Mint,V(0,1.52f,4.21f),V(.38f,1.22f,.054f),.011f);
            p.Plate(Mint,V(0,1.52f,4.217f),V(1.22f,.38f,.054f),.011f);
            frame.Part("Ward"+s,V(3.39f*s,.55f,-.04f),p);

            var top = new PanelMesh();
            top.Plate(Slate,Vector3.zero,V(2.67f,.22f,8.47f),.31f);
            top.Plate(Ceramic,V(0,.16f,0),V(2.46f,.17f,8.26f),.29f);
            top.Plate(Team,V(0,.268f,2.99f),V(2.19f,.066f,1.73f),.21f);
            Crest(top,V(0,.32f,2.99f),1.37f);
            Turbine(top,V(0,.312f,-2.82f),.95f,42+s*2);
            Vent(top,V(.13f*s,.28f,1.3f),1.42f,1.13f,7);
            top.Plate(Steel,V(0,.3f,-1.43f),V(1.14f,.16f,.53f),.073f);
            frame.Part("WardRoof"+s,V(3.44f*s,3.13f,-.03f),top);

            var rack = new PanelMesh();
            rack.Plate(Ink,Vector3.zero,V(1.73f,.15f,1.59f),.12f);
            for(int i=-1;i<=1;i++)
            {
                Vector3 a=V(i*.53f,.26f,0);
                rack.Beam(i==0 ? Slate : Silver,a-V(0,0,.68f),a+V(0,0,.68f),.215f,sides:14);
                foreach(int end in Sides)
                {
                    rack.Beam(Bronze,a+V(0,0,.435f*end),a+V(0,0,.535f*end),.242f);
                    rack.Beam(Steel,a+V(0,0,.68f*end),a+V(0,0,.782f*end),.176f,.085f);
                }
            }
            frame.Part("Oxygen"+s,V(3.62f*s,3.438f,-.015f),rack);
        }

        private static void LandingPad(Frame frame)
        {
            var drum=new PanelMesh();
            drum.Beam(Ink,Vector3.zero,V(0,.55f,0),2.59f,2.38f,32);
            drum.Arc(Team,V(0,.29f,0),2.55f,.18f,.18f);
            for(int i=0;i<16;i++)
            {
                float a=i*22.5f;
                drum.Plate(Steel,Quaternion.Euler(0,a,0)*V(0,.34f,2.49f),V(.27f,.68f,.32f),.06f,yaw:a);
            }
            frame.Part("TriageDrum",V(0,3.31f,-.26f),drum);
            var pad = new PanelMesh();
            pad.Beam(Slate,Vector3.zero,V(0,.19f,0),2.66f,2.59f,40);
            pad.Arc(Steel,V(0,.194f,0),2.56f,.24f,.117f,count:40);
            pad.Beam(Ink,V(0,.17f,0),V(0,.246f,0),2.245f,sides:40);
            for(int i=0;i<8;i++)
            {
                pad.Arc(i%2==0 ? Chalk : Gold,V(0,.27f,0),2.42f,.106f,.044f,i*45+3,38,count:6);
                pad.Arc(Mint,V(0,.257f,0),2.115f,.052f,.027f,i*45+11,23,count:4);
            }
            pad.Plate(MedicalPaint, V(0,.306f,0),V(1.08f,.094f,1.08f),.013f);
            for(int i=0;i<4;i++)
            {
                float yaw=i*90;
                var q=Quaternion.Euler(0,yaw,0);
                pad.Plate(Steel,q*V(0,.269f,1.21f),V(1.23f,.069f,1.43f),.054f,yaw:yaw);
                pad.Plate(MedicalPaint,q*V(0,.326f,1.173f),V(1.08f,.054f,1.254f),.025f,yaw:yaw);
                pad.Plate(Mint,q*V(0,.321f,1.865f),V(.81f,.045f,.076f),.022f,yaw:yaw);
            }
            frame.Part("MedicalPad",V(0,3.87f,-.26f),pad);
        }

        private static void Laboratory(Frame frame, int s)
        {
            for(int end=-1;end<=1;end+=2)
            {
                var lab=new PanelMesh();
                lab.Plate(Ink,V(0,1.18f,0),V(2.53f,2.51f,4.03f),.46f,.9f);
                lab.Plate(Ceramic,V(0,.71f,0),V(2.69f,1.16f,4.12f),.51f,.9f);
                lab.Plate(Team,V(0,1.16f,0),V(2.59f,.32f,4.11f),.47f);
                lab.Plate(Lens,V(0,1.94f,0),V(2.36f,1.06f,3.97f),.43f,.88f);
                lab.Plate(Slate,V(0,2.55f,0),V(2.51f,.42f,4.19f),.38f,.91f);
                lab.Plate(Ivory,V(0,2.807f,0),V(2.15f,.15f,3.85f),.39f);
                for(int j=-1;j<=1;j++)
                {
                    float z=j*1.27f;
                    lab.Plate(Steel,V(1.197f*s,1.72f,z),V(.22f,2.16f,.18f),.04f,roll:5*s);
                    lab.Plate(Signal,V(1.182f*s,2.28f,z+.365f),V(.066f,.063f,.46f),.012f);
                }
                lab.Plate(Signal,V(0,2.18f,1.971f*end),V(1.38f,.075f,.066f),.018f);
                lab.Plate(Team,V(0,2.921f,1.23f*end),V(1.94f,.079f,1.02f),.17f);
                Crest(lab,V(0,2.985f,1.23f*end),1.1f);
                Vent(lab,V(.26f*s,2.91f,-.51f*end),1.2f,1.79f,9);
                frame.Part($"Lab{s}_{end}",V(3.34f*s,.56f,2.17f*end-.14f),lab);
            }
            var spine=new PanelMesh();
            spine.Plate(Ink,Vector3.zero,V(1.53f,.41f,4.43f),.22f);
            spine.Plate(Steel,V(0,.19f,0),V(1.4f,.26f,4.26f),.19f);
            spine.Plate(Slate,V(0,.4f,0),V(1.14f,.28f,4.03f),.15f);
            foreach(int edge in Sides)
                spine.Beam(Bronze,V(.528f*edge,.41f,-1.75f),V(.528f*edge,.41f,1.75f),.064f);
            for(int j=0;j<7;j++)
                spine.Plate(j==3 ? Signal : Ink,V(0,.57f,.405f*j-1.2f),V(.82f,.072f,.22f),.032f);
            frame.Part("Cooler"+s,V(3.44f*s,3.38f,0),spine);
        }

        private static void BindDome(GameObject root, Transform frame)
        {
            if (!root.TryGetComponent<ResearchDomeMotion>(out var drive))
                drive = root.AddComponent<ResearchDomeMotion>();
            AndroidAssembly.Set(drive, "_center", root.GetComponent<SupportCenter>());
            AndroidAssembly.Set(drive, "_team", root.GetComponent<TeamComponent>());
            AndroidAssembly.Set(drive, "_inner", frame.Find("Meridian0"));
            AndroidAssembly.Set(drive, "_outer", frame.Find("Meridian1"));
        }

        private static void Observatory(Frame frame)
        {
            const float innerTrack = 2.24f, spacing = .3f;
            var housing=new PanelMesh();
            housing.Beam(Ink,Vector3.zero,V(0,.64f,0),2.82f,2.41f,24);
            housing.Arc(Bronze,V(0,.21f,0),2.74f,.167f,.116f,count:24);
            housing.Arc(Team,V(0,.51f,0),2.59f,.32f,.27f,count:24);
            housing.Arc(Steel,V(0,.71f,0),2.57f,.55f,.22f,count:24);
            housing.Arc(Ink,V(0,.91f,0),2.64f,.59f,.19f,count:48);
            for (int i=0;i<2;i++)
                housing.Arc(Bronze,V(0,1.031f,0),innerTrack+i*spacing+.09f,.18f,.07f,count:48);
            for(int i=0;i<12;i++)
            {
                float a=i*30;
                housing.Plate(Ivory,Quaternion.Euler(0,a,0)*V(0,.52f,2.56f),V(.49f,.91f,.37f),.084f,pitch:-24,yaw:a);
                housing.Arc(Signal,V(0,.92f,0),2.658f,.044f,.057f,a+7,16,count:4);
            }
            frame.Part("Rotunda",V(0,3.31f,-.35f),housing);

            var dome=new PanelMesh();
            dome.Spindle(Lens,32,new(2.04f,0,2.04f,0),new(1.92f,.44f,1.92f,0),
                new(1.56f,.87f,1.56f,0),new(.98f,1.19f,.98f,0),new(.34f,1.34f,.34f,0));
            for(int j=0;j<8;j++)
            {
                var q=Quaternion.Euler(0,j*45,0);
                Vector3 a=q*V(0,.06f,2.05f), b=q*V(0,.45f,1.94f), c=q*V(0,.89f,1.58f);
                Vector3 d=q*V(0,1.21f,.98f), e=q*V(0,1.35f,.39f);
                dome.Beam(Ink,a,b,.074f);
                dome.Beam(Steel,b,c,.062f);
                dome.Beam(Steel,c,d,.054f);
                dome.Beam(Bronze,d,e,.045f);
            }
            dome.Beam(Gold,V(0,1.29f,0),V(0,1.46f,0),.48f,.37f,16);
            dome.Beam(Signal,V(0,1.458f,0),V(0,1.54f,0),.28f,.21f,16);
            frame.Part("Observatory",V(0,4.023f,-.35f),dome);

            for(int i=0;i<2;i++)
            {
                var ring=new PanelMesh();
                float track=innerTrack+i*spacing;
                float radius=track+.08f;
                ring.Arc(i==0?Gold:Silver,Vector3.zero,radius,.16f,.155f,0,180,count:32);
                ring.Arc(Ink,V(0,.091f,0),radius-.017f,.124f,.064f,0,180,count:32);
                for(int k=0;k<6;k++)
                    ring.Arc(Signal,V(0,.13f,0),radius-.034f,.083f,.025f,k*30+7,16,count:5);
                // При зустрічному русі опори мають розминутись навіть на одному азимуті.
                foreach(int s in Sides)
                    ring.Beam(Bronze,V(s*track,-.13f,0),V(s*track,.13f,0),.115f,sides:12);
                frame.Part("Meridian"+i,V(0,4.48f,-.35f),ring).localRotation=Quaternion.Euler(-58,45+i*90,0);
            }
        }
    }
}
