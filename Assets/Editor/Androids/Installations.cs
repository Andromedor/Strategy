using UnityEngine;
using static Strategy.Art.Editor.Enamel;
using static Strategy.Art.Editor.Frame;

namespace Strategy.Art.Editor
{
    internal static class Installations
    {
        internal static void Standard(Frame frame,Vector3 point)
        {
            var p=new PanelMesh();
            p.Beam(Ink,Vector3.zero,V(0,.63f,0),.19f,.104f,12);
            p.Beam(Steel,V(0,.5f,0),V(0,4.69f,0),.069f,.037f,12);
            p.Beam(Gold,V(0,4.61f,0),V(0,4.94f,0),.089f,.008f,8);
            p.Banner();
            frame.Part("Standard",point,p).localRotation=Quaternion.Euler(0,34,0);
        }

        internal static void Catwalk(PanelMesh p,Vector3 anchor,float length)
        {
            for(int i=0;i<7;i++)
                p.Beam(Steel,anchor+V(0,0,i*length/6),anchor+V(0,.54f,i*length/6),.024f);
            for(int j=0;j<2;j++)
                p.Beam(j==0?Steel:Gold,anchor+V(0,.25f+j*.3f,0),anchor+V(0,.25f+j*.3f,length),.025f);
        }

        public static void Factory(Frame frame)
        {
            Standard(frame,V(2.49f,5.68f,-2.04f));
            var floor=new PanelMesh();
            floor.Plate(Ink,V(0,.16f,0),V(9.9f,.32f,14.8f),.82f);
            floor.Plate(Steel,V(0,.32f,0),V(9.68f,.11f,14.66f),.78f);
            floor.Plate(Slate,V(0,.4f,1),V(6.05f,.11f,12.64f),.46f);
            for(int i=0;i<18;i++)
                floor.Plate(Ink,V(0,.47f,-4.5f+i*.67f),V(5.56f,.04f,.54f),.11f);
            foreach(int s in Sides)
            {
                floor.Plate(Gold,V(2.38f*s,.515f,1),V(.09f,.03f,12.51f),.02f);
                for(int i=0;i<7;i++)
                    floor.Plate(Ice,V(2.66f*s,.52f,3.55f+i*.54f),V(.2f,.04f,.26f),.02f);
            }
            frame.Part("Apron",Vector3.zero,floor);
            var core=new PanelMesh();
            core.Plate(Ink,Vector3.zero,V(8,4.7f,5.5f),.53f,.91f);
            for(int i=0;i<10;i++)
                core.Plate(Slate,V(0,-1.8f+i*.4f,2.73f),V(6.2f,.29f,.17f),.05f);
            frame.Part("Foundry",V(0,2.65f,-4.13f),core);
            foreach(int s in Sides)
            {
                for(int i=0;i<3;i++)
                {
                    var bay=new PanelMesh();
                    bay.Plate(Ink,Vector3.zero,V(2.14f,4.56f,4.47f),.42f,.83f);
                    bay.Plate(Slate,V(s*.1f,-1.33f,0),V(2.31f,1.38f,4.52f),.37f,.94f);
                    bay.Plate(i==1?Team:Ivory,V(.66f*s,.55f,0),V(.86f,2.55f,4.35f),.27f,.87f,roll:s*8);
                    bay.Plate(Gold,V(s*1.04f,.33f,0),V(.16f,.13f,4.16f),.05f);
                    bay.Plate(Ivory,V(0,2.07f,0),V(1.92f,.65f,4.38f),.43f,.83f);
                    bay.Plate(Team,V(0,2.42f,1.22f),V(1.58f,.066f,.7f),.11f);
                    Vent(bay,V(0,2.42f,-.45f),1.14f,1.9f,9);
                    for(int k=0;k<6;k++)
                        bay.Plate(k%2==0?Black:Gold,V(1.183f*s,-1.6f,-1.49f+k*.53f),V(.11f,.62f,.3f),.02f,pitch:31);
                    foreach(int e in Sides)
                    {
                        bay.Beam(Bronze,V(1.16f*s,-1.8f,1.62f*e),V(1.16f*s,1.8f,1.62f*e),.071f);
                        bay.Beam(Steel,V(1.16f*s,1.79f,1.62f*e),V(.69f*s,2.51f,1.62f*e),.084f);
                    }
                    for(int j=0;j<4;j++)
                    {
                        bay.Plate(Black,V(1.01f*s,.94f,j*.76f-1.14f),V(.12f,.84f,.15f),.04f,roll:8*s);
                        bay.Plate(Amber,V(1.1f*s,.87f,j*.76f-1.14f),V(.05f,.48f,.065f),.01f,roll:8*s);
                    }
                    frame.Part("Bay"+s+"_"+i,V(s*3.77f,2.59f,-4.58f+i*4.58f),bay);
                }
                var tower=new PanelMesh();
                tower.Beam(Slate,V(0,-1.36f,0),V(0,1.23f,0),.8f,.64f,12);
                for(int i=0;i<4;i++)
                    tower.Arc(i==2?Amber:Gold,V(0,.03f+i*.36f,0),.72f,.12f,.12f,count:16);
                tower.Beam(Black,V(0,1.2f,0),V(0,1.32f,0),.59f);
                tower.Arc(Amber,V(0,1.33f,0),.56f,.15f,.06f);
                frame.Part("Chimney"+s,V(s*3.65f,6.3f,-5.14f),tower);
            }
            var roof=new PanelMesh();
            roof.Plate(Ink,Vector3.zero,V(6.14f,1.16f,10.9f),.38f,.95f);
            roof.Plate(Ceramic,V(0,.66f,0),V(5.75f,.29f,10.45f),.54f,.94f);
            roof.Plate(Slate,V(0,.84f,0),V(4.89f,.13f,9.78f),.57f);
            foreach(int s in Sides)
            {
                Turbine(roof,V(1.21f*s,.94f,-3.42f),1.07f,41+s*2);
                Catwalk(roof,V(2.48f*s,.75f,-4.4f),8.81f);
                roof.Plate(Team,V(1.95f*s,.94f,1.3f),V(.65f,.1f,6.18f),.12f);
                for(int j=0;j<5;j++)
                    roof.Plate(Gold,V(s*2.8f,-.09f,j*1.91f-3.7f),V(.27f,1.59f,.18f),.04f);
            }
            roof.Arc(Gold,V(0,.94f,.41f),1.48f,.048f,.04f);
            Crest(roof,V(0,.96f,.41f),1.95f);
            Vent(roof,V(0,.94f,3.34f),2.92f,1.53f,7);
            frame.Part("Gantry",V(0,4.91f,-1.26f),roof);
            var gate=new PanelMesh();
            for(int i=0;i<7;i++)
                gate.Plate(i==2?Team:Slate,V(0,-.29f-i*.56f,0),V(5.86f,.543f,.32f),.1f);
            foreach(int s in Sides)
            {
                gate.Plate(Ceramic,V(s*2.44f,-1.96f,.18f),V(.28f,3.91f,.16f),.06f);
                gate.Plate(Amber,V(s*2.44f,-1.55f,.27f),V(.15f,1.46f,.04f),.01f);
                gate.Plate(Gold,V(s*.47f,-1.92f,.18f),V(1.2f,.18f,.08f),.02f,roll:32*s);
            }
            frame.Part("BlastDoor",V(0,4.39f,4.03f),gate);
        }

        public static void Citadel(Frame frame)
        {
            Standard(frame,V(3.85f,5.15f,1.25f));
            var plinth=new PanelMesh();
            plinth.Plate(Ink,V(0,.31f,0),V(13.6f,.62f,13.6f),3);
            plinth.Plate(Steel,V(0,.72f,0),V(13.3f,.28f,13.3f),3,.95f);
            plinth.Plate(Slate,V(0,.97f,0),V(12.6f,.37f,12.6f),2.86f);
            for(int j=0;j<6;j++)
                plinth.Plate(j==5?Gold:Ink,V(0,1.1f-j*.17f,5.35f+j*.34f),V(4.1f,.22f,.46f),.09f);
            frame.Part("Dais",Vector3.zero,plinth);
            var hall=new PanelMesh();
            hall.Plate(Ink,Vector3.zero,V(10.65f,3.95f,10.65f),2.68f,.81f);
            hall.Plate(Glass,V(0,1.32f,0),V(9.79f,.81f,9.79f),2.33f);
            hall.Plate(Ivory,V(0,1.94f,0),V(10.32f,.68f,10.32f),2.72f,.88f);
            hall.Plate(Gold,V(0,1.69f,0),V(10.36f,.13f,10.36f),2.69f);
            hall.Plate(Team,V(0,2.29f,0),V(8.81f,.12f,8.81f),2.36f);
            hall.Plate(Black,V(0,-.28f,5.12f),V(4.45f,3.25f,.85f),.32f,.82f);
            for(int i=0;i<8;i++)
                hall.Plate(i==5?Team:Steel,V(0,-1.54f+i*.34f,5.58f),V(3.46f,.32f,.17f),.03f);
            frame.Part("Operations",V(0,2.81f,0),hall);
            foreach(int s in Sides)
            foreach(int end in Sides)
            {
                var wing=new PanelMesh();
                wing.Plate(Ink,Vector3.zero,V(3.48f,3.55f,3.78f),.82f,.86f);
                wing.Plate(Ivory,V(0,.32f,0),V(3.52f,2.37f,3.83f),.81f,.89f);
                wing.Plate(Team,V(0,.55f,0),V(3.51f,.51f,3.79f),.78f,.96f);
                wing.Plate(Slate,V(0,1.77f,0),V(3.18f,.39f,3.41f),.74f);
                Turbine(wing,V(0,2.02f,0),1.27f,32+s*2+end);
                Catwalk(wing,V(s*1.37f,1.98f,-.84f),1.68f);
                for(int k=0;k<7;k++)
                    wing.Plate(Slate,V(0,-1.17f+k*.155f,end*1.87f),V(1.66f,.086f,.234f),.04f,pitch:17);
                for(int j=0;j<3;j++)
                    wing.Plate(Gold,V(s*1.17f,.58f,end*(.14f+j*.31f)),V(.78f,3.14f,.13f),.05f,roll:s*8);
                frame.Part("Bastion"+s+"_"+end,V(4.34f*s,2.63f,4.19f*end),wing);
            }
            for(int i=0;i<3;i++)
            {
                float r=4.42f-.81f*i;
                var drum=new PanelMesh();
                drum.Beam(Ink,V(0,-.62f,0),V(0,.5f,0),r,r-.33f,24);
                drum.Arc(i==1?Team:Ivory,V(0,.37f,0),r+.025f,.87f,.38f);
                drum.Arc(Gold,V(0,.59f,0),r-.12f,.09f,.11f);
                for(int j=0;j<24;j++)
                {
                    Quaternion q=Quaternion.Euler(0,15*j,0);
                    drum.Plate(j%3==0?Team:Ice,q*V(0,-.08f,r-.08f),V(.48f,.19f,.21f),.045f,yaw:15*j);
                }
                frame.Part("Rotunda"+i,V(0,5.48f+1.11f*i,0),drum);
            }
            Crown(frame,V(0,8.21f,0),1.02f);
        }

        private static void Crown(Frame frame,Vector3 position,float scale)
        {
            var crown=new PanelMesh();
            crown.Beam(Black,Vector3.zero,V(0,.36f,0),2.36f,2.13f,24);
            crown.Arc(Team,V(0,.38f,0),1.92f,.39f,.13f);
            crown.Beam(Ice,V(0,.41f,0),V(0,2.21f,0),.46f,.12f,6);
            foreach(int s in Sides)
            {
                crown.Plate(Ivory,V(s*.94f,1.66f,0),V(.79f,2.52f,.67f),.22f,.39f,roll:-s*14);
                crown.Plate(Team,V(s*1.37f,2.29f,0),V(.32f,3.9f,.48f),.12f,.32f,roll:-s*17);
                crown.Arc(Gold,V(0,2.36f,-.14f),2.19f,.155f,.2f,s==1?8:188,151,90);
            }
            frame.Part("Beacon",position,crown).localScale=Vector3.one*scale;
        }

        public static void Relay(Frame frame)
        {
            Standard(frame,V(1.48f,3.16f,-11.62f));
            var foot=new PanelMesh();
            foot.Plate(Ink,V(0,.25f,0),V(4.3f,.51f,12.21f),1.38f);
            foot.Plate(Steel,V(0,.59f,0),V(4.1f,.32f,11.94f),1.19f,.9f);
            foot.Plate(Slate,V(0,.84f,0),V(3.59f,.2f,11.37f),1.1f);
            frame.Part("Rail",V(0,0,-11.96f),foot);
            for(int i=0;i<3;i++)
            {
                var silo=new PanelMesh();
                silo.Beam(Ink,Vector3.zero,V(0,2.34f,0),1.89f,1.57f,12);
                silo.Arc(Team,V(0,1.42f,0),1.78f,.33f,.71f,count:12);
                silo.Arc(Gold,V(0,1.06f,0),1.81f,.18f,.09f,count:12);
                silo.Arc(Ivory,V(0,2.33f,0),1.77f,.47f,.37f,count:12);
                for(int j=0;j<6;j++)
                {
                    float a=j*60;
                    silo.Plate(Ivory,Quaternion.Euler(0,a,0)*V(0,1.22f,1.78f),V(.29f,2.49f,.21f),.052f,pitch:-7,yaw:a);
                }
                if(i>0) Turbine(silo,V(0,2.51f,0),1.22f,31+i*3);
                frame.Part("Relay"+i,V(0,.87f,-7.96f-i*4),silo);
            }
            var mast=new PanelMesh();
            mast.Beam(Slate,Vector3.zero,V(0,2.13f,0),1.23f,.76f,8);
            mast.Beam(Glass,V(0,1.69f,0),V(0,2.61f,0),1.54f,2,12);
            mast.Arc(Ice,V(0,2.49f,0),2,.32f,.16f,count:12);
            mast.Beam(Ivory,V(0,2.6f,0),V(0,3.08f,0),2.14f,1.7f,12);
            frame.Part("Lookout",V(0,3.2f,-7.96f),mast);
            Crown(frame,V(0,6.23f,-7.96f),.71f);
        }
    }
}
