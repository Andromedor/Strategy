using UnityEngine;
using static Strategy.Art.Editor.Enamel;
using static Strategy.Art.Editor.Frame;

namespace Strategy.Art.Editor
{
    internal static class Carrier
    {
        public static void Build(Frame frame)
        {
            var fuselage=new PanelMesh();
            fuselage.Plate(Ink,Vector3.zero,V(4.6f,2.65f,13.73f),1.84f,.79f,sweep:-.73f);
            fuselage.Plate(Ivory,V(0,.99f,-.31f),V(4.27f,1.1f,12.17f),1.57f,.67f);
            fuselage.Plate(Glass,V(0,.51f,5.22f),V(3.73f,1.66f,3.81f),1.07f,.73f,sweep:-.71f);
            fuselage.Plate(Ice,V(0,.52f,6.72f),V(1.39f,.107f,.16f),.06f);
            fuselage.Plate(Slate,V(0,1.55f,1.9f),V(2.92f,.14f,3.35f),.61f);
            Crest(fuselage,V(0,1.65f,1.91f),1.92f);
            Vent(fuselage,V(0,1.59f,-2.19f),2.29f,3.87f,11);
            foreach(int side in Sides)
            {
                fuselage.Beam(Ink,V(side*.51f,-.15f,7.14f),V(side*.31f,1.35f,6.44f),.084f);
                fuselage.Beam(Silver,V(side*.7f,1.41f,4.75f),V(side*.73f,2.12f,4.34f),.057f,.014f);
                for(int j=0;j<5;j++)
                    fuselage.Plate(Ink,V(side*1.78f,1.13f,j*.91f-3.21f),V(.32f,.37f,.45f),.061f);
            }
            fuselage.Beam(Steel,V(-1.59f,0,-6.89f),V(1.59f,0,-6.89f),.17f);
            frame.Part("FlightDeck",Vector3.zero,fuselage);
            foreach(int s in Sides)
            {
                var wing=new PanelMesh();
                wing.Plate(Slate,V(-.27f*s,0,0),V(1.79f,1.24f,8.69f),.31f,.79f);
                wing.Plate(Ivory,V(s*1.26f,0,0),V(5.46f,.81f,1.66f),.49f,.93f);
                wing.Plate(Team,V(s*1.62f,.414f,0),V(3.08f,.083f,1.58f),.19f);
                wing.Plate(s<0?new Color32(209,35,25,90):new Color32(43,181,114,90),
                    V(s*3.95f,0,0),V(.22f,.25f,.58f),.08f);
                foreach(int end in Sides)
                {
                    wing.Beam(Ink,V(0,0,end*3.29f),V(s*1.1f,0,end*3.29f),.52f,.47f,16);
                    wing.Beam(Bronze,V(s*.52f,0,end*3.29f),V(s*.71f,0,end*3.29f),.54f,sides:16);
                }
                wing.Plate(Ivory,V(s*.42f,1.38f,-5.61f),V(.57f,3.96f,3.47f),.21f,.51f,roll:-s*22,sweep:-1.36f);
                wing.Plate(Team,V(s*.97f,2.85f,-6.82f),V(.54f,.49f,2.09f),.23f,roll:-s*22);
                wing.Beam(Steel,V(0,0,-3),V(0,0,-7.66f),.83f,1.03f,16);
                wing.Beam(Ice,V(0,0,-7.65f),V(0,0,-7.84f),.86f,.77f,16);
                frame.Part("Spar"+s,V(s*2.68f,0,0),wing);
                var flap=new PanelMesh();
                flap.Plate(Slate,V(0,0,-.64f),V(1.52f,.17f,1.37f),.22f,.91f);
                flap.Plate(Team,V(0,.086f,-1.02f),V(1.35f,.04f,.23f),.065f);
                frame.Part("Flap"+s,V(s*.79f,0,-6.89f),flap);
                var clamp=new PanelMesh();
                clamp.Beam(Steel,V(0,0,-3.88f),V(0,0,3.88f),.25f,sides:12);
                for(int i=0;i<7;i++)
                {
                    float z=i*1.1f-3.3f;
                    clamp.Beam(Slate,V(0,0,z),V(0,-1.98f,z),.13f,.17f,8);
                    if(i<6) clamp.Beam(Bronze,V(0,-.26f,z),V(0,-1.96f,z+1.1f),.073f);
                    clamp.Plate(i%2==0?Gold:Black,V(0,-2.13f,i*1.1f-3.3f),V(.59f,.54f,.94f),.09f);
                }
                frame.Part("Jaw"+s,V(s*2.13f,-.86f,0),clamp);
                foreach(int end in Sides)
                {
                    string id=s+"_"+end;
                    var duct=new PanelMesh();
                    duct.Arc(Ink,Vector3.zero,2.22f,.71f,1.78f);
                    duct.Arc(Ivory,V(0,.73f,0),2.28f,.61f,.53f);
                    duct.Arc(Team,V(0,.46f,0),2.32f,.54f,.31f);
                    duct.Arc(Gold,V(0,1.01f,0),1.87f,.08f,.07f);
                    duct.Arc(Ice,V(0,-.97f,0),1.97f,.32f,.39f);
                    duct.Beam(Ink,V(0,-.74f,0),V(0,.69f,0),.36f,.27f,12);
                    for(int i=0;i<6;i++)
                    {
                        Quaternion q=Quaternion.Euler(0,i*60,0);
                        duct.Beam(Slate,V(0,-.41f,0),q*V(0,-.41f,1.64f),.072f);
                        duct.Arc(Steel,V(0,1.014f,0),2.216f,.177f,.08f,i*60,42,0,6);
                    }
                    var pod=frame.Part("Duct"+id,V(s*5.59f,0,end*3.29f),duct);
                    var fan=new PanelMesh();
                    fan.Beam(Steel,V(0,-.25f,0),V(0,.26f,0),.37f,.21f,14);
                    fan.Beam(Gold,V(0,.26f,0),V(0,.35f,0),.21f,.095f,14);
                    for(int i=0;i<7;i++)
                    {
                        float angle=i*(360f/7);
                        var q=Quaternion.Euler(0,angle,0);
                        fan.Plate(Steel,q*V(0,0,.86f),V(.33f,.078f,1.19f),.102f,.81f,
                            yaw:angle,roll:s*end*24);
                        fan.Plate(i==0?Gold:Ivory,q*V(0,0,1.36f),V(.34f,.087f,.114f),.04f,
                            yaw:angle,roll:s*end*24);
                    }
                    frame.Part("Fan"+id,V(0,.7f,0),fan,pod);
                }
            }
        }
    }
}
