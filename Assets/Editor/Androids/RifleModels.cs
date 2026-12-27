using UnityEngine;
using Strategy.Data;
using Strategy.Units;
using static UnityEngine.Mathf;
using static Strategy.Art.Editor.Enamel;
using static Strategy.Art.Editor.Frame;

namespace Strategy.Art.Editor
{
    internal static class RifleModels
    {
        private static readonly Color32 Cloth=new(48,48,55,245), Fold=new(62,61,68,245),
            Leather=new(39,36,39,224), Thread=new(137,128,111,245), Glove=new(35,33,37,224),
            Pearl=new(204,201,192,255), Blush=new(128,86,80,250);

        public static void Build(Frame frame,bool female, UnitData data)
        {
            frame.Infantry = true;
            var role = data.Weapon;
            bool heavy = role == InfantryArm.Glaive || role == InfantryArm.Launcher;
            var p=new PanelMesh();
            float w=female?.170f:.197f, hip=female?.164f:.155f;
            // Візуальний профіль відрізняється за роллю без зміни довжин суглобів.
            if(role==InfantryArm.Marksman) w*=.96f;
            if(heavy) w*=1.035f;
            p.Spindle(Cloth,22,new(hip,-.064f,.115f,0),new(hip,.008f,.118f,0),
                new(w*.72f,.158f,.084f,.012f),new(w*.8f,.23f,.095f,.024f),
                new(w*.95f,.326f,.136f,.041f),new(w,.404f,.115f,.038f),
                new(w,.453f,.093f,.041f),new(.065f,.486f,.069f,.048f));
            p.Spindle(Black,18,new(.079f,.448f,.081f,.041f),new(.062f,.512f,.066f,.052f),
                new(.062f,.572f,.065f,.065f));
            p.Spindle(Thread,18,new(.073f,.505f,.074f,.051f),new(.073f,.51f,.074f,.051f));
            p.Spindle(Leather,20,new(hip*.934f,.067f,.12f,0),new(hip*.85f,.119f,.115f,0));
            p.Plate(Thread,V(0,.091f,.119f),V(.071f,.051f,.015f),.005f);
            p.Plate(Black,V(0,.091f,.13f),V(.052f,.032f,.009f),.003f);
            for(int i=0;i<4;i++)
            {
                float y=.158f+i*.053f, z=.105f+i*.022f;
                foreach(int s in Sides)
                {
                    float x=s*(.036f+.008f*i);
                    p.Beam(Thread,V(x,y,z),V(x,y,z+.011f),.008f,.006f,7);
                    p.Beam(Fold,V(0,y-.012f,z),V(x,y,z),.005f);
                }
            }
            foreach(int s in Sides)
            {
                p.Beam(Thread,V(0,.356f,.183f),V(s*.086f,.445f,.125f),.005f,.002f,6);
                p.Beam(Thread,V(0,.376f,.176f),V(s*.05f,.444f,.142f),.004f,.002f,6);
                p.Plate(Leather,V(s*.137f,.083f,-.062f),V(.058f,.097f,.109f),.017f,roll:-s*15);
                p.Plate(Bronze,V(s*.156f,.091f,-.048f),V(.027f,.027f,.029f),.006f);
                p.Plate(Team,V(s*w,.473f,.045f),V(.095f,.019f,.125f),.017f,roll:-s*11);
                p.Beam(Leather,V(0,.13f,-.092f),V(s*w,.448f,-.045f),.014f);
            }
            p.Beam(Team,V(0,.423f,.14f),V(0,.458f,.133f),.017f,.011f);
            if(role!=InfantryArm.Rifle) SpecialistKit.Armour(p,role);
            FieldGear.Add(p,role,female);
            Transform chest=frame.Part("Harness",V(0,.986f,0),p);
            if (heavy) SpecialistKit.Helmet(frame,chest,role);
            else Head(frame,chest,female,role);
            if (heavy || data.IsMelee) SpecialistKit.Faulds(frame,hip);
            else if (female) Garment(frame,hip,role==InfantryArm.Marksman);
            else FieldJacket(frame);
            var pivot=Child(chest,"Rifle",V(.107f,.429f,.143f));
            Transform weapon=data.IsMelee ? SpecialistKit.Blade(frame,pivot,role) :
                role==InfantryArm.Launcher ? SpecialistKit.Launcher(frame,pivot) :
                Weapon(frame,pivot,female,role==InfantryArm.Marksman);
            Transform tip=weapon.Find("Muzzle");
            Child(pivot,"Muzzle",weapon.localPosition+tip.localPosition);
            var item=weapon.gameObject.AddComponent<InfantryWeapon>();
            item.enabled=false;
            AndroidAssembly.Set(item,"_profile",data);
            AndroidAssembly.Set(item,"_model",weapon.GetComponent<MeshRenderer>());
            AndroidAssembly.Set(item,"_mount",weapon.localPosition);
            AndroidAssembly.Set(item,"_leftGrip",weapon.Find("Grip-1"));
            AndroidAssembly.Set(item,"_rightGrip",weapon.Find("Grip1"));
            AndroidAssembly.Set(item,"_tip",tip);
            foreach(int s in Sides)
            {
                Legs(frame,s,female,heavy||data.IsMelee);
                Arm(frame,chest,s,w,female,weapon,heavy||data.IsMelee);
            }
        }

        private static void FieldJacket(Frame frame)
        {
            var coat=new PanelMesh();
            coat.Spindle(Cloth,32,new(.19f,-.099f,.137f,0),new(.19f,-.05f,.135f,0),
                new(.167f,.021f,.124f,0),new(.149f,.072f,.114f,0));
            coat.Spindle(Fold,32,new(.191f,-.096f,.138f,0),new(.191f,-.084f,.138f,0));
            foreach(int side in Sides)
            {
                coat.Beam(Leather,V(side*.062f,-.089f,.131f),V(side*.052f,.068f,.11f),.005f);
                coat.Beam(Gold,V(side*.055f,-.016f,.125f),V(side*.055f,-.016f,.132f),.009f);
                coat.Beam(Fold,V(side*.083f,.015f,.109f),V(side*.158f,-.026f,.068f),.01f);
            }
            coat.MarkCloth(0,.071f,-.105f,.65f);
            frame.Part("Coat",V(0,.986f,0),coat);
        }

        private static void Garment(Frame frame,float hip,bool marksman)
        {
            var skirt=new PanelMesh();
            float r=marksman?.285f:.315f,h=marksman?-.243f:-.284f;
            Vector3 Folded(int index,float a,Vector3 v)
            {
                float t=Clamp01((.09f-v.y)/(.09f-h));
                float fold=Sin(11*a+.43f*t)+.27f*Sin(21*a-t*.9f);
                float back=Max(0,-Sin(a));
                v.x*=1+.07f*fold*t;
                v.z+=t*t*(.012f*fold-.023f);
                v.y-=t*t*(back*.096f+.012f*Cos(5*a));
                return v;
            }
            skirt.Profile(Cloth,64,Folded,new(r,h,r*.82f,0),new(r*.95f,h+.036f,r*.79f,0),
                new(hip+.039f,-.047f,.171f,0),new(hip*.93f,.075f,.117f,0));
            skirt.Profile(Thread,64,Folded,new(r+.003f,h+.006f,r*.82f+.004f,0),new(r+.003f,h+.011f,r*.82f+.004f,0));
            skirt.Profile(Leather,64,Folded,new(r+.002f,h+.016f,r*.82f+.002f,0),new(r*.96f,h+.04f,r*.8f,0));
            for(int j=0;j<PanelMesh.CountForDetail(24,8);j++)
            {
                int hemCount=PanelMesh.CountForDetail(24,8); float arc=2*PI/hemCount, a=j*arc;
                Vector3 Hem(float angle,float lift) => Folded(0,angle,V((r+.01f-lift*.28f)*Cos(angle),h+lift,
                    (r*.82f+.011f-lift*.21f)*Sin(angle)));
                skirt.Beam(Thread,Hem(a,.023f),Hem(a+arc*.46f,j%2==0?.068f:.045f),.0027f,.002f,5);
                skirt.Beam(Thread,Hem(a+arc*.46f,j%2==0?.068f:.045f),Hem(a+arc*.94f,.023f),.002f,.0027f,5);
            }
            skirt.MarkCloth(0,.038f,-.34f,1f);
            frame.Part("Coat",V(0,.986f,0),skirt);
        }

        private static void Head(Frame frame,Transform chest,bool female,InfantryArm role)
        {
            var p=new PanelMesh();
            Color32 skin=female?new(223,187,164,250):new(202,164,140,250);
            if(role==InfantryArm.Marksman) skin=new(215,175,151,250);
            if(role==InfantryArm.Sabre) skin=new(230,191,164,250);
            float jaw=female?(role==InfantryArm.Sabre?1.03f:.93f):1.12f;
            p.Spindle(skin,28,new(.023f,-.114f,.033f,.064f),new(.046f*jaw,-.099f,.060f,.041f),
                new(.073f*jaw,-.064f,.084f,.021f),new(.086f,-.025f,.096f,.014f),
                new(.088f,.033f,.098f,.008f),new(.083f,.081f,.089f,.001f),new(.033f,.119f,.039f,0));
            p.Spindle(skin,12,new(.008f,-.061f,.006f,.107f),new(.010f,-.052f,.011f,.111f),
                new(.006f,-.034f,.008f,.109f),new(.004f,-.019f,.005f,.101f));
            foreach(int s in Sides)
            {
                p.Beam(Blush,V(0,-.078f,.108f),V(s*.018f,-.076f,.104f),.0022f,.0008f,7);
                p.Beam(skin,V(.084f*s,-.039f,.003f),V(.091f*s,.014f,.002f),.015f);
                p.Beam(Thread,V(.093f*s,-.037f,.004f),V(.094f*s,-.068f,.004f),.004f,.001f,6);
            }
            bool mask=role==InfantryArm.Sabre;
            if(mask) SpecialistKit.Mask(p);
            else p.Profile(Black,32,(i,a,v)=>v+V(0,.012f*Abs(Cos(a)),0),
                    new(.094f,-.035f,.106f,.012f),new(.097f,-.017f,.108f,.011f),new(.096f,.022f,.107f,.011f));
            foreach(int s in Sides)
            {
                p.Beam(Bronze,V(s*.093f,-.015f,.041f),V(s*.105f,-.015f,.041f),.021f,sides:12);
                p.Beam(Black,V(s*.103f,-.015f,.041f),V(s*.109f,-.015f,.041f),.016f);
                p.Beam(Ice,V(s*.109f,-.015f,.041f),V(s*.11f,-.015f,.041f),.007f);
                if(!mask) p.Beam(Fold,V(0,-.026f,.119f),V(s*.064f,-.019f,.093f),.0025f,.001f,6);
            }
            Color32 hair=female?new(232,230,219,255):new(213,210,202,255);
            if(mask) hair=new(223,194,139,255);
            if(role==InfantryArm.Marksman) hair=new(138,64,48,255);
            Color32 roots=(Color32)Color.Lerp(hair,Cloth,.11f);
            p.Spindle(roots,28,new(.102f,.002f,.104f,-.012f),new(.11f,.067f,.115f,-.008f),
                new(.081f,.116f,.092f,-.003f),new(.044f,.137f,.052f,-.01f),new(.006f,.142f,.01f,0));
            Hair(p,hair,female,role);
            Transform head=frame.Part("Optics",V(0,.638f,.099f),p,chest);
            var ties=new PanelMesh();
            if(female)
            {
                ties.Arc(Black,V(0,-.029f,-.002f),.126f,.012f,.024f,0,180,90,22);
                ties.Beam(Bronze,V(0,0,0),V(0,.019f,-.062f),.056f,.05f);
                int freeStrands=PanelMesh.CountForDetail(10,4); int start=ties.VertexCount; for(int j=0;j<freeStrands;j++)
                {
                    float a=j*.78f, l=mask?.54f:role==InfantryArm.Marksman?.256f:.363f;
                    var shade=(Color32)Color.Lerp(hair,j%3==0?Pearl:Leather,.044f*(j%5));
                    ties.Lock(shade,V(0,.004f,-.016f),V(.11f*Cos(a),.109f,-.193f),
                        V(.069f*Cos(a)+.035f,-l+.052f*Sin(a),-.133f+.066f*Sin(a)),.031f);
                }
                ties.MarkCloth(start,.02f,-.49f,.45f);
            }
            else
            {
                int start=ties.VertexCount;
                foreach(int s in Sides)
                    ties.Tress(Black,V(0,-.031f,.009f),V(.045f*s,-.105f,-.068f),V(.077f*s,-.267f,-.089f),.013f);
                ties.MarkCloth(start,-.03f,-.267f,.85f);
            }
            frame.Part("Ties",V(0,.055f,-.094f),ties,head);
        }

        private static void Hair(PanelMesh hair,Color32 color,bool female,InfantryArm role)
        {
            // Дві зміщені сукупності пасом закривають проділ, тонкий верхній шар розбиває силует.
            int layers=PanelMesh.BuildDetail==0?3:PanelMesh.BuildDetail==1?2:1; for(int layer=0;layer<layers;layer++)
            {
                int count=PanelMesh.CountForDetail(layer==2?12:layer==1?20:26,8);
                for(int i=0;i<count;i++)
                {
                    float a=2*PI*(i+.42f*layer)/count;
                    float x=Cos(a),z=Sin(a),jitter=Sin(i*2.397f+layer*11);
                    bool fringe=z>.48f;
                    float length=role==InfantryArm.Sabre?.047f:role==InfantryArm.Marksman?.088f:female?.15f:.067f;
                    float end=fringe?.012f+.023f*jitter+.009f*x:-length*(1-.34f*z)+.012f*jitter;
                    if(fringe && role==InfantryArm.Sabre) end+=.037f;
                    float sweep=(role==InfantryArm.Marksman?-.067f:role==InfantryArm.Sabre?.032f:female?-.028f:.042f)+.013f*Sin(a*3+layer);
                    var root=V(-sweep*.64f+x*.018f,.14f+.002f*layer,-.022f+z*.017f);
                    float lift=layer*.007f+.005f*jitter;
                    var bend=V(x*(.145f+lift)+sweep*Max(z,0),.109f+lift,(.155f+lift)*z+(fringe?.025f:-.011f));
                    var tip=V(.112f*x+sweep*Max(0,z)+.01f*jitter,end+.008f*layer,
                        fringe?.129f-.046f*x*x:.111f*z-.018f);
                    if(layer==2) tip+=V(x*.015f,-.025f,z*.012f);
                    var shade=(Color32)Color.Lerp(color,jitter>0?Color.white:Cloth,.15f*Abs(jitter));
                    hair.Lock(shade,root,bend,tip,layer==2?.0032f:.028f-layer*.005f+.003f*jitter);
                }
            }
        }

        private static void Legs(Frame frame,int s,bool female,bool armoured)
        {
            var thigh=new PanelMesh();
            var boot=new PanelMesh();
            // Захисні штани на всіх модульних ногах.
            {
                var stocking=female&&!armoured?new Color32(65,61,65,245):Cloth;
                thigh.Spindle(stocking,14,new(.056f,-.448f,.062f,.014f),new(.06f,-.36f,.065f,.009f),
                    new(.083f,-.22f,.09f,-.012f),new(.091f,-.117f,.101f,0),new(.081f,0,.082f,0));
                thigh.Spindle(Leather,14,new(.061f,-.46f,.068f,.014f),new(.068f,-.337f,.073f,.009f));
                thigh.Spindle(Thread,14,new(.069f,-.352f,.075f,.009f),new(.07f,-.345f,.076f,.009f));
            }
            var hip=frame.Part("Hip"+s,V(s*.098f,.944f,s*.026f),thigh);
            boot.Spindle(Leather,16,new(.045f,-.436f,.058f,.012f),new(.041f,-.343f,.049f,.003f),
                new(.055f,-.226f,.066f,-.014f),new(.064f,-.139f,.074f,-.017f),
                new(.062f,-.036f,.066f,-.008f),new(.061f,.028f,.062f,0));
            var shoe=new PanelMesh();
            shoe.Spindle(Glove,16,new(.059f,-.107f,.129f,.063f),new(.064f,-.069f,.138f,.067f),
                new(.058f,-.042f,.12f,.057f),new(.046f,.005f,.057f,.009f));
            shoe.Spindle(Black,16,new(.062f,-.12f,.134f,.064f),new(.064f,-.096f,.138f,.064f));
            shoe.Plate(Leather,V(0,-.091f,-.024f),V(.102f,.049f,.094f),.022f);
            for(int i=0;i<4;i++) shoe.Plate(Fold,V(0,-.044f+i*.012f,.111f-i*.017f),V(.081f,.009f,.014f),.004f,pitch:31);
            for(int j=0;j<3;j++)
            {
                float y=-.298f-.038f*j;
                boot.Beam(Fold,V(0,y,0),V(0,y+.023f,0),.058f,.056f,12);
                boot.Plate(Bronze,V(s*.051f,y+.012f,.02f),V(.014f,.018f,.039f),.004f);
            }
            boot.Beam(Thread,V(.047f*s,-.034f,.034f),V(.045f*s,-.292f,.023f),.003f);
            if(armoured)
            {
                boot.Plate(Ink,V(0,-.03f,.065f),V(.127f,.178f,.083f),.032f,.78f,pitch:-11);
                boot.Plate(Bronze,V(0,-.186f,.054f),V(.051f,.252f,.024f),.008f,.65f);
                shoe.Plate(Bronze,V(0,-.069f,.156f),V(.111f,.049f,.077f),.019f,.74f,pitch:17);
            }
            var calf=frame.Part("Knee"+s,V(0,-.444f,0),boot,hip);
            frame.Part("Ankle"+s,V(0,-.38f,0),shoe,calf);
        }

        private static void Arm(Frame frame,Transform chest,int s,float w,bool female,Transform weapon,bool armoured)
        {
            var sleeve=new PanelMesh();
            float cap=female?.082f:.079f;
            sleeve.Spindle(Cloth,16,new(.046f,-.309f,.045f,0),new(.048f,-.213f,.05f,0),
                new(.06f,-.137f,.062f,0),new(cap,-.071f,cap,0),new(cap,.006f,cap,0),new(.041f,.045f,.041f,0));
            sleeve.Spindle(Team,16,new(.061f,-.157f,.062f,0),new(.066f,-.122f,.07f,0));
            sleeve.Spindle(Thread,16,new(.062f,-.165f,.063f,0),new(.062f,-.16f,.063f,0));
            if(armoured)
            {
                sleeve.Spindle(Ink,14,new(.098f,-.088f,.106f,0),new(.106f,-.026f,.114f,0),new(.068f,.055f,.074f,0));
                sleeve.Spindle(Gold,14,new(.1f,-.084f,.108f,0),new(.102f,-.074f,.11f,0));
            }
            var upper=frame.Part("Sleeve"+s,V(s*w,.423f,.039f),sleeve,chest);
            var arm=new PanelMesh();
            arm.Spindle(Leather,14,new(.031f,-.289f,.031f,0),new(.034f,-.219f,.034f,0),
                new(.052f,-.104f,.052f,0),new(.043f,-.016f,.043f,0),new(.027f,.027f,.027f,0));
            arm.Spindle(Fold,14,new(.046f,-.218f,.046f,0),new(.056f,-.172f,.056f,0));
            arm.Beam(Thread,V(0,-.183f,0),V(0,-.178f,0),.057f,sides:14);
            arm.Beam(Glove,V(0,-.264f,0),V(0,-.302f,0),.033f,.038f);
            arm.Beam(Bronze,V(0,-.252f,0),V(0,-.244f,0),.037f,.039f);
            arm.Plate(Ink,V(.027f*s,-.133f,0),V(.047f,.16f,.074f),.019f,1.15f,roll:-s*6);
            var fore=frame.Part("Glove"+s,V(0,-.302f,0),arm,upper);
            var hand=new PanelMesh();
            hand.Beam(Glove,V(0,.029f,0),V(0,-.022f,0),.04f,.044f);
            hand.Plate(Fold,V(s*.019f,.007f,0),V(.041f,.06f,.075f),.014f);
            for(int j=0;j<4;j++)
            {
                float z=j*.018f-.027f;
                hand.Beam(Glove,V(.025f*s,0,z),V(s*.023f,-.039f,z),.011f,.009f,6);
                hand.Beam(Glove,V(.023f*s,-.039f,z),V(-.019f*s,-.042f,z),.009f,.007f,6);
            }
            hand.Beam(Glove,V(-s*.013f,.021f,.025f),V(-s*.031f,-.014f,.038f),.015f,.01f,7);
            frame.Part("Hand"+s,V(0,-.323f,0),hand,fore);
            Transform grip=weapon.Find("Grip"+s);
            Strategy.Presentation.RifleGait.HoldRifle(upper,fore,grip,s);
        }

        private static Transform Weapon(Frame frame,Transform pivot,bool female,bool marksman)
        {
            var p=new PanelMesh();
            float length=marksman?1.297f:female?.845f:.936f;
            if(marksman)
            {
                p.Beam(Ink,V(0,.104f,.28f),V(0,.104f,.54f),.034f,.056f,16);
                p.Beam(Ice,V(0,.104f,.54f),V(0,.104f,.544f),.046f,sides:16);
                p.Beam(Slate,V(0,.01f,.62f),V(0,.01f,.92f),.035f,.026f);
                foreach(int s in Sides) p.Beam(Ink,V(0,-.02f,.62f),V(s*.062f,-.053f,.864f),.011f);
            }
            p.Plate(Black,V(0,-.029f,-.043f),V(.049f,.119f,.036f),.012f,pitch:7);
            p.Plate(Ink,V(0,-.014f,.037f),V(.046f,.069f,.163f),.014f,.9f);
            p.Beam(Steel,V(0,0,.064f),V(0,0,.217f),.018f);
            p.Plate(Black,V(0,0,.269f),V(.069f,.084f,.252f),.012f,.81f);
            p.Plate(Slate,V(0,.024f,.27f),V(.073f,.042f,.232f),.011f);
            p.Plate(Black,V(0,-.081f,.193f),V(.041f,.11f,.046f),.009f,pitch:21);
            p.Plate(Steel,V(0,-.062f,.236f),V(.028f,.011f,.089f),.004f);
            p.Plate(Ink,V(0,-.064f,.318f),V(.046f,.087f,.082f),.009f,pitch:-6);
            p.Plate(Slate,V(0,-.136f,.341f),V(.045f,.099f,.082f),.01f,pitch:-21);
            p.Plate(Black,V(0,-.185f,.361f),V(.056f,.019f,.091f),.006f,pitch:-21);
            p.Beam(Steel,V(0,.008f,.37f),V(0,.008f,length),.015f,.011f,12);
            p.Beam(Ink,V(0,.008f,.366f),V(0,.008f,.631f),.043f,.036f,8);
            p.Plate(Black,V(0,.049f,.38f),V(.04f,.012f,.494f),.004f);
            for(int j=0;j<21;j++)
                p.Plate(Steel,V(0,.058f,.151f+j*.023f),V(.04f,.009f,.01f),.003f);
            for(int j=0;j<8;j++)
                p.Plate(Black,V(0,.012f,.39f+j*.03f),V(.086f,.014f,.017f),.003f);
            p.Plate(Ink,V(0,.073f,.233f),V(.047f,.042f,.109f),.01f);
            p.Beam(Black,V(0,.104f,.117f),V(0,.104f,.319f),.031f,.026f,14);
            p.Beam(Slate,V(0,.104f,.28f),V(0,.104f,.356f),.027f,.039f,14);
            p.Beam(Glass,V(0,.104f,.353f),V(0,.104f,.358f),.032f,sides:14);
            p.Plate(Slate,V(0,.036f,.618f),V(.029f,.105f,.022f),.006f);
            p.Beam(Black,V(0,.008f,length-(female?.172f:.075f)),V(0,.008f,length),female?.028f:.022f,sides:12);
            p.Beam(Steel,V(0,.008f,length-.034f),V(0,.008f,length-.023f),.029f);
            p.Beam(Black,V(0,.008f,length),V(0,.008f,length+.003f),.014f);
            for(int i=0;i<4;i++)
            {
                p.Beam(Glove,V(-.036f,-.042f,.45f+i*.016f),V(.032f,-.023f,.45f+i*.016f),.011f);
                p.Beam(Glove,V(.029f,-.056f-i*.015f,.21f),V(-.022f,-.056f-i*.015f,.203f),.01f);
            }
            Transform gun=frame.Part("Rifle",Vector3.zero,p,pivot);
            gun.name="Weapon";
            Child(gun,"Muzzle",V(0,.008f,length+.006f));
            Child(gun,"Grip-1",V(-.037f,-.047f,.438f));
            Child(gun,"Grip1",V(.025f,-.079f,.178f));
            return gun;
        }
    }
}
