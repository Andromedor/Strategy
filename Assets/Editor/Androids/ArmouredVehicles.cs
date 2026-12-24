using UnityEngine;
using static Strategy.Art.Editor.Enamel;
using static Strategy.Art.Editor.Frame;

namespace Strategy.Art.Editor
{
    internal static class ArmouredVehicles
    {
        public static void GunCarriage(Frame frame,bool artillery)
        {
            float w=artillery?1.55f:1.22f, z=artillery?2.38f:2;
            var hull=new PanelMesh();
            hull.Plate(Black,V(0,.64f,0),V(2*w,.78f,2*z+.28f),.38f,.93f);
            hull.Plate(Slate,V(0,1,0),V(2*w+.22f,.54f,2*z+.64f),.48f,.84f,sweep:-.24f);
            hull.Plate(Ink,V(0,1.28f,-.15f),V(2*w,.13f,2*z-.13f),.34f);
            hull.Plate(Ceramic,V(0,1.17f,z-.53f),V(1.6f*w,.16f,1.48f),.28f,.95f,pitch:17);
            hull.Plate(Ink,V(0,1.27f,z-.55f),V(.82f,.085f,1.41f),.12f,pitch:17);
            hull.Plate(Team,V(0,1.32f,z-.55f),V(.32f,.035f,1.4f),.045f,pitch:17);
            hull.Beam(Steel,V(0,1.26f,-.28f),V(0,1.48f,-.28f),w*.75f,sides:24);
            hull.Arc(Gold,V(0,1.45f,-.28f),w*.79f,.06f,.065f);
            foreach(int s in Sides)
            {
                Vent(hull,V(s*.48f,1.36f,-z+.3f),.8f,.84f,8);
                hull.Plate(Black,V(s*.74f,.88f,z+.17f),V(.52f,.26f,.23f),.06f);
                hull.Plate(Ice,V(s*.74f,.92f,z+.3f),V(.4f,.073f,.04f),.01f);
                hull.Beam(Bronze,V(s*.8f,.79f,-z),V(s*.8f,.85f,-z-.42f),.15f,.18f);
                hull.Beam(Black,V(s*.8f,.85f,-z-.4f),V(s*.8f,.86f,-z-.43f),.14f);
                RunningGear(frame,s,w,z,artillery?8:7);
            }
            frame.Part("Keel",Vector3.zero,hull);
            var turret=new PanelMesh();
            float width=artillery?2.26f:2.05f, height=artillery?.98f:.63f;
            turret.Plate(Ink,V(0,.21f,-.1f),V(width,.46f,2.34f),.43f,.97f);
            turret.Plate(Slate,V(0,height*.59f,-.22f),V(width,height,2.42f),.49f,.8f,sweep:-.18f);
            turret.Plate(Ivory,V(0,height*1.09f,-.4f),V(width*.8f,.12f,1.87f),.31f,.94f);
            turret.Plate(Ink,V(0,height*1.09f+.07f,-.38f),V(.96f,.06f,1.87f),.12f);
            Crest(turret,V(0,height*1.09f+.106f,-.59f),.86f);
            turret.Plate(Glass,V(0,height*1.09f+.13f,.26f),V(.69f,.24f,.35f),.085f,.82f);
            turret.Plate(Ice,V(0,height*1.09f+.14f,.44f),V(.49f,.07f,.029f),.006f);
            foreach(int s in Sides)
            {
                turret.Plate(Team,V(s*.62f,height*1.09f+.066f,-.42f),V(.21f,.04f,1.47f),.03f);
                turret.Plate(Steel,V(s*.79f,.23f,-1.14f),V(.68f,.47f,.69f),.09f);
                turret.Beam(Gold,V(s*.8f,.38f,-1.15f),V(s*.8f,.98f,-1.15f),.059f,.033f);
                turret.Beam(Ink,V(s*.8f,.98f,-1.15f),V(s*.87f,s<0?1.68f:1.35f,-1.26f),.027f,.011f);
            }
            if(artillery)
            {
                turret.Plate(Ink,V(0,.58f,-1.17f),V(2.74f,1.19f,1.12f),.21f,.91f);
                turret.Plate(Ceramic,V(0,1.17f,-1.24f),V(2.56f,.18f,.91f),.16f);
                Vent(turret,V(0,1.28f,-1.28f),1.38f,.58f,6);
                foreach(int s in Sides)
                {
                    turret.Plate(Team,V(s*.98f,1.286f,-1.24f),V(.29f,.062f,.8f),.05f);
                    var feed=new PanelMesh();
                    feed.Plate(Ink,Vector3.zero,V(.57f,1.06f,2.14f),.14f,.88f);
                    feed.Plate(Team,V(0,.41f,0),V(.57f,.27f,2.09f),.13f,.8f);
                    for(int i=0;i<5;i++)
                    {
                        float a=-.76f+i*.38f;
                        feed.Plate(Slate,V(.27f*s,-.079f,a),V(.139f,.69f,.31f),.046f);
                        feed.Plate(Gold,V(.348f*s,.081f,a),V(.019f,.069f,.22f),.006f);
                        feed.Plate(Ivory,V(0,.568f,a),V(.37f,.051f,.18f),.025f);
                    }
                    frame.Part("Magazine"+s,V(s*1.42f,2.03f,-1.31f),feed);
                }
            }
            Transform yaw=frame.Part("Mantle",V(0,1.46f,artillery?-.67f:-.18f),turret);
            Cupola(frame,yaw,height);
            if(artillery)
                foreach(int s in Sides) frame.Root.Find("Magazine"+s).SetParent(yaw,true);
            foreach(int s in Sides)
            {
                var cheek=new PanelMesh();
                cheek.Plate(Ceramic,Vector3.zero,V(.72f,height*.94f,2.13f),.28f,.55f,yaw:s*-18,sweep:-.32f);
                cheek.Plate(Team,V(0,.02f,.15f),V(.738f,height*.96f,.28f),.06f,.56f,yaw:s*-18,sweep:-.32f);
                for(int i=0;i<3;i++)
                    cheek.Beam(Steel,V(s*.18f,-.06f,-.35f-.17f*i),V(s*.4f,.24f,-.28f-.17f*i),.068f,.08f);
                cheek.Plate(Gold,V(s*.24f,-.17f,.14f),V(.077f,.09f,1.27f),.02f,yaw:-s*15);
                frame.Part("Cheek"+s,V(s*width*.445f,height*.52f,.16f),cheek,yaw);
            }
            var gun=new PanelMesh();
            float length=artillery?5.07f:3.06f;
            gun.Beam(Black,V(-.46f,0,0),V(.46f,0,0),.34f,sides:16);
            gun.Beam(Steel,Vector3.zero,V(0,0,length),.164f,.106f,16);
            gun.Plate(Ink,V(0,0,.53f),V(.55f,.53f,1.27f),.1f,.84f);
            gun.Plate(Ivory,V(0,.22f,.66f),V(.49f,.12f,1.12f),.1f,.92f);
            gun.Plate(Team,V(0,.292f,.77f),V(.22f,.025f,.68f),.02f);
            for(int i=0;i<5;i++)
                gun.Beam(i==4?Gold:Ink,V(0,0,1.14f+i*.12f),V(0,0,1.22f+i*.12f),.207f);
            if(artillery)
            {
                gun.Plate(Slate,V(0,.024f,2.21f),V(.48f,.4f,1.59f),.09f,.77f);
                for(int j=0;j<5;j++)
                    gun.Plate(j==0?Gold:Ivory,V(0,.228f,2.02f+j*.19f),V(.34f,.048f,.107f),.023f);
                foreach(int s in Sides)
                {
                    gun.Beam(Bronze,V(.24f*s,-.16f,.1f),V(.24f*s,-.16f,2.24f),.083f);
                    gun.Beam(Silver,V(.24f*s,-.16f,2.24f),V(.24f*s,-.16f,3.07f),.047f);
                }
                gun.Plate(Ink,V(0,-.09f,3.07f),V(.65f,.42f,.31f),.1f);
                gun.Beam(Ivory,V(0,0,1.76f),V(0,0,2.86f),.18f,.17f);
            }
            gun.Beam(Gold,V(0,0,length-.77f),V(0,0,length-.68f),.14f);
            gun.Plate(Slate,V(0,0,length-.28f),V(.42f,.385f,.61f),.08f,.92f);
            for(int i=0;i<3;i++)
                gun.Plate(Black,V(0,0,length-.17f-i*.13f),V(.45f,.19f,.074f),.016f,pitch:20);
            gun.Beam(Black,V(0,0,length),V(0,0,length+.035f),.142f);
            gun.Arc(Gold,V(0,0,length+.038f),.16f,.024f,.018f,tilt:90,count:16);
            Transform pitch=frame.Part("Breech",V(0,height*.57f,.82f),gun,yaw);
            if(artillery) pitch.localRotation=Quaternion.Euler(-16,0,0);
            Child(pitch,"Muzzle",V(0,0,length+.08f));
        }

        private static void Cupola(Frame frame,Transform yaw,float height)
        {
            var mount=new PanelMesh();
            mount.Beam(Black,Vector3.zero,V(0,.107f,0),.32f,.27f,16);
            mount.Beam(Steel,V(0,.11f,0),V(0,.32f,0),.133f,.102f,12);
            mount.Plate(Slate,V(0,.36f,0),V(.31f,.16f,.32f),.046f,.85f);
            Transform ring=frame.Part("Cupola",V(.48f,height*1.09f+.08f,-.72f),mount,yaw);
            var mg=new PanelMesh();
            mg.Plate(Ink,Vector3.zero,V(.14f,.18f,.73f),.028f);
            mg.Plate(Steel,V(0,.102f,-.05f),V(.148f,.052f,.54f),.02f);
            mg.Beam(Black,V(0,0,.28f),V(0,0,1.45f),.052f,.031f,12);
            mg.Beam(Slate,V(0,0,1.39f),V(0,0,1.58f),.056f,.047f,12);
            mg.Beam(Black,V(0,0,1.57f),V(0,0,1.586f),.032f);
            for(int i=0;i<7;i++)
                mg.Beam(Steel,V(0,0,.36f+.044f*i),V(0,0,.385f+.044f*i),.063f);
            mg.Plate(Ceramic,V(.243f,-.077f,-.064f),V(.224f,.262f,.31f),.026f);
            mg.Plate(Black,V(.239f,.066f,-.064f),V(.24f,.045f,.33f),.028f);
            mg.Plate(Slate,V(-.152f,.075f,.08f),V(.147f,.161f,.29f),.028f);
            mg.Beam(Ice,V(-.154f,.084f,.211f),V(-.154f,.084f,.243f),.042f);
            for(int j=0;j<6;j++)
                mg.Beam(Bronze,V(.079f+j*.032f,.1f,-.082f),V(.079f+j*.032f,.1f,.056f),.014f,sides:6);
            var gun=frame.Part("MachineGun",V(0,.481f,0),mg,ring);
            Child(gun,"SecondaryMuzzle",V(0,0,1.6f));
        }

        private static void RunningGear(Frame frame,int s,float w,float z,int wheels)
        {
            var gear=new PanelMesh();
            gear.Plate(Black,V(-s*.091f,.042f,0),V(.37f,.49f,z*2),.14f);
            for(int i=0;i<wheels;i++)
            {
                float a=Mathf.Lerp(-z,z,i/(wheels-1f));
                gear.Beam(Slate,V(s*.105f,.224f,a+.185f),V(s*.134f,-.051f,a),.074f,.094f);
            }
            Transform suspension=frame.Part("Suspension"+s,V(w*s,.438f,0),gear);
            for(int i=0;i<wheels;i++)
            {
                bool drive=i==0, end=drive||i==wheels-1;
                float radius=end?.353f:.306f;
                float wheelZ=Mathf.Lerp(-z,z,i/(wheels-1f));
                Vector3 P(float x)=>V(s*x,0,0);
                var wheel=new PanelMesh();
                wheel.Beam(Black,P(-.305f),P(.31f),drive?.313f:radius,sides:24);
                wheel.Beam(Ink,P(.303f),P(.327f),radius*.91f,sides:20);
                wheel.Beam(Steel,P(.327f),P(.342f),radius*.8f,radius*.73f,20);
                wheel.Beam(Black,P(.342f),P(.346f),radius*.66f,sides:18);
                wheel.Beam(Slate,P(.345f),P(.372f),.109f,.091f,12);
                wheel.Beam(drive?Gold:Ceramic,P(.371f),P(.387f),.073f,sides:6);
                for(int j=0;j<(drive?10:6);j++)
                {
                    float angle=j*(drive?36:60);
                    Quaternion q=Quaternion.Euler(angle,0,0);
                    wheel.Plate(Slate,q*V(s*.348f,.135f,0),V(.027f,.141f,.052f),.01f,pitch:angle);
                    Vector3 offset=q*V(0,.142f,0);
                    wheel.Beam(j==0?Gold:Silver,P(.36f)+offset,P(.375f)+offset,.018f,sides:6);
                    if(drive)
                        wheel.Plate(Steel,q*V(0,.333f,0),V(.601f,.072f,.086f),.024f,.75f,pitch:angle);
                }
                wheel.Plate(Gold,V(s*.345f,radius*.762f,0),V(.014f,.031f,.065f),.005f);
                frame.Part("Roller"+s+"_"+i,V(0,end?0:-.047f,wheelZ),wheel,suspension);
            }
            for(int j=0;j<2;j++)
            {
                var skirt=new PanelMesh();
                skirt.Plate(Ink,V(0,0,0),V(.87f,.44f,z+.31f),.14f,.8f);
                for(int i=0;i<3;i++)
                {
                    float step=(z+.31f)/3, a=(i-1)*step;
                    Color32 shade=i==1?Slate:Ivory;
                    if(i==1) skirt.Plate(Team,V(.467f*s,-.047f,a),V(.048f,.36f,step*.78f),.02f,roll:s*11);
                    skirt.Plate(shade,V(0,.17f,a),V(.83f,.26f,step-.025f),.076f,.87f);
                    skirt.Plate(shade,V(.41f*s,-.04f,a),V(.095f,.52f,step-.04f),.025f,roll:s*11);
                    skirt.Plate(Gold,V(.478f*s,-.22f,a),V(.05f,.055f,step-.08f),.013f,roll:s*11);
                    foreach(int end in Sides)
                    {
                        skirt.Beam(Slate,V(s*.23f,.296f,a+end*.19f),V(s*.23f,.322f,a+end*.19f),.044f,sides:6);
                        skirt.Plate(Bronze,V(s*.023f,.303f,a+end*.26f),V(.276f,.029f,.036f),.006f);
                        skirt.Plate(Ink,V(s*.478f,.012f,a+end*.21f),V(.04f,.101f,.083f),.01f);
                    }
                    if(i==1) Vent(skirt,V(0,.302f,a),.31f,.36f,4);
                }
                frame.Part("Skirt"+s+"_"+j,V(s*w,1.12f,(j==0?-1:1)*(z+.33f)*.5f),skirt);
            }
        }

        public static void Scout(Frame frame)
        {
            var body=new PanelMesh();
            body.Plate(Ink,V(0,.73f,0),V(1.23f,.64f,3.73f),.23f,.97f);
            body.Plate(Ivory,V(0,1.038f,0),V(1.41f,.406f,3.64f),.26f,.92f,sweep:-.12f);
            body.Plate(Black,V(0,.735f,1.855f),V(.741f,.313f,.096f),.036f);
            for(int j=0;j<5;j++)
                body.Plate(Steel,V(0,.613f+j*.059f,1.906f),V(.68f,.023f,.034f),.008f,pitch:19);
            body.Plate(Team,V(0,1.19f,1.07f),V(.63f,.19f,1.18f),.14f,.86f,pitch:11);
            body.Plate(Glass,V(0,1.37f,.47f),V(1.26f,.47f,1.34f),.23f,.62f,sweep:-.29f);
            body.Plate(Slate,V(0,1.61f,.19f),V(.94f,.12f,.88f),.16f);
            Crest(body,V(0,1.68f,.25f),.61f);
            Vent(body,V(0,1.26f,-1.32f),1,.68f,6);
            foreach(int s in Sides)
            {
                body.Plate(Slate,V(s*.741f,.877f,0),V(.415f,.596f,1.021f),.094f,.872f);
                body.Plate(Black,V(s*.926f,.538f,0),V(.214f,.078f,.912f),.036f);
                for(int j=0;j<6;j++)
                    body.Plate(Steel,V(s*.987f,.578f,-.36f+.141f*j),V(.09f,.013f,.078f),.008f);
                body.Beam(Ink,V(s*.56f,.498f,1.77f),V(s*.56f,.629f,1.934f),.046f);
                body.Beam(Slate,V(s*.56f,.629f,1.934f),V(s*.08f,.629f,1.934f),.049f);
                body.Plate(Ice,V(s*.39f,.86f,1.84f),V(.38f,.107f,.076f),.014f);
                body.Plate(Amber,V(s*.375f,.875f,-1.874f),V(.224f,.069f,.046f),.014f);
                for(int i=0;i<2;i++)
                {
                    float z=i==0?-1.13f:1.13f;
                    body.Plate(Ceramic,V(.91f*s,1.195f,z),V(.713f,.147f,1.186f),.125f,.84f);
                    body.Plate(Team,V(.91f*s,1.274f,z),V(.463f,.026f,.27f),.036f);
                    body.Beam(Ink,V(.52f*s,.568f,z),V(1.026f*s,.568f,z),.139f,.102f,12);
                    foreach(int end in Sides)
                    {
                        body.Beam(Slate,V(s*.52f,.448f,z+end*.254f),V(s*.914f,.493f,z),.042f);
                        body.Plate(Slate,V(.936f*s,1.046f,z+.503f*end),
                            V(.61f,.089f,.334f),.046f,pitch:end*41);
                    }
                    var tire=new PanelMesh();
                    tire.Beam(Black,V(-.133f,0,0),V(.133f,0,0),.477f,sides:32);
                    foreach(int edge in Sides)
                    {
                        tire.Beam(Black,V(.133f*edge,0,0),V(.189f*edge,0,0),.477f,.427f,32);
                        tire.Beam(Black,V(.189f*edge,0,0),V(.205f*edge,0,0),.427f,.327f,32);
                    }
                    tire.Beam(Steel,V(s*.203f,0,0),V(s*.222f,0,0),.306f,.296f,24);
                    tire.Beam(Ink,V(s*.221f,0,0),V(s*.23f,0,0),.271f,.256f,24);
                    tire.Beam(Slate,V(s*.23f,0,0),V(s*.261f,0,0),.147f,.126f,16);
                    tire.Beam(Bronze,V(s*.261f,0,0),V(s*.282f,0,0),.082f,.073f,8);
                    for(int t=0;t<8;t++)
                    {
                        var q=Quaternion.Euler(t*45,0,0);
                        tire.Plate(Slate,q*V(s*.235f,.195f,0),V(.029f,.15f,.05f),.009f,pitch:t*45);
                        tire.Beam(Silver,q*V(s*.259f,.103f,0),q*V(s*.274f,.103f,0),.014f,sides:6);
                        tire.Beam(Ink,q*V(s*.222f,.283f,0),q*V(s*.236f,.283f,0),.014f,sides:6);
                    }
                    tire.Plate(Gold,V(s*.209f,.372f,0),V(.027f,.032f,.083f),.009f);
                    var rubber=new Color32(34,33,32,255);
                    for(int t=0;t<24;t++)
                    foreach(int edge in Sides)
                    {
                        float angle=t*15+edge*2.9f;
                        var q=Quaternion.Euler(angle,0,0);
                        tire.Plate(rubber,q*V(edge*.093f,.491f,0),V(.186f,.051f,.081f),
                            .023f,.94f,pitch:angle,roll:0,sweep:.014f*edge);
                    }
                    frame.Part((i==0?"Aft":"Fore")+s,V(s*1.054f,.52f,z),tire);
                }
            }
            var pod=new PanelMesh();
            pod.Beam(Slate,V(0,0,0),V(0,.53f,0),.53f,.34f,16);
            pod.Plate(Ivory,V(0,.52f,0),V(1.36f,.42f,1.06f),.23f,.79f);
            pod.Plate(Team,V(0,.74f,0),V(.87f,.061f,.84f),.12f);
            Turbine(pod,V(0,.794f,0),.31f);
            foreach(int s in Sides)
            {
                pod.Beam(Steel,V(s*.43f,.56f,-.31f),V(s*.44f,.87f,-.39f),.034f);
                pod.Beam(Ink,V(s*.44f,.87f,-.39f),V(s*.48f,1.24f,-.46f),.022f,.006f);
                for(int j=0;j<4;j++)
                    body.Plate(Gold,V(s*.979f,.95f,-.4f+j*.23f),V(.088f,.187f,.051f),.012f,pitch:28);
            }
            pod.Plate(Ice,V(0,.58f,.5f),V(.42f,.094f,.08f),.02f);
            frame.Part("Keel",Vector3.zero,body);
            Transform yaw=frame.Part("Mantle",V(0,1.22f,-.81f),pod);
            var barrels=new PanelMesh();
            foreach(int s in Sides)
            {
                barrels.Plate(Ink,V(.4f*s,0,.37f),V(.29f,.29f,.89f),.072f);
                barrels.Beam(Steel,V(s*.4f,0,.6f),V(s*.4f,0,1.96f),.089f,.064f);
                barrels.Beam(Gold,V(s*.4f,0,1.55f),V(s*.4f,0,1.73f),.111f);
                barrels.Beam(Black,V(s*.4f,0,1.73f),V(s*.4f,0,1.99f),.105f);
            }
            Transform pitch=frame.Part("Breech",V(0,.58f,.17f),barrels,yaw);
            Child(pitch,"Muzzle",V(0,0,2));
            foreach(int s in Sides) Child(pitch,"Muzzle"+s,V(s*.4f,0,2));
        }
    }
}
