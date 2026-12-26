using UnityEngine;
using static Strategy.Art.Editor.Enamel;
using static Strategy.Art.Editor.Frame;

namespace Strategy.Art.Editor
{
    internal static class Quarters
    {
        public static void Build(Frame frame)
        {
            Installations.Standard(frame,V(2.91f,5.55f,-1.53f));
            var p=new PanelMesh();
            p.Plate(Ink,V(0,.13f,0),V(9.86f,.26f,9.79f),.55f);
            p.Plate(Slate,V(0,.29f,0),V(9.75f,.1f,9.68f),.53f);
            for(int i=0;i<13;i++)
            {
                float z=i*.57f-2.69f;
                p.Plate(Ceramic,V(0,.348f,z),V(3.02f,.037f,.527f),.024f);
                foreach(int s in Sides) p.Plate(i%3==0?Gold:Black,V(s*1.27f,.37f,z),V(.129f,.026f,.44f),.014f);
            }
            frame.Part("Muster",Vector3.zero,p);
            foreach(int s in Sides)
            {
                for(int deck=0;deck<2;deck++)
                for(int block=0;block<2;block++)
                {
                    var bay=new PanelMesh();
                    bay.Plate(Ink,Vector3.zero,V(2.96f,2.43f,4.12f),.19f);
                    bay.Plate(deck==0?Slate:Ceramic,V(0,.04f,0),V(3.03f,1.99f,4.17f),.18f);
                    for(int i=0;i<13;i++)
                    {
                        float z=i*.304f-1.82f;
                        bay.Plate(Slate,V(s*1.523f,.01f,z),V(.09f,2.1f,.066f),.014f);
                    }
                    foreach(int end in Sides)
                    {
                        bay.Plate(Ink,V(0,.27f,end*2.091f),V(2.61f,1.03f,.115f),.05f);
                        for(int j=0;j<3;j++)
                        {
                            bay.Plate(Glass,V((j-1)*.82f,.27f,end*2.16f),V(.723f,.76f,.05f),.019f);
                            bay.Plate(j==1?Amber:Steel,V((j-1)*.82f,.55f,end*2.193f),V(.561f,.046f,.036f),.008f);
                        }
                        bay.Plate(Team,V(0,-.63f,end*2.12f),V(2.73f,.33f,.09f),.038f);
                        bay.Plate(Steel,V(0,.91f,end*2.17f),V(2.96f,.11f,.43f),.037f,pitch:end*14);
                        bay.Plate(Ink,V(1.556f*s,.163f,end*.91f),V(.11f,.84f,1.34f),.04f);
                        bay.Plate(Glass,V(1.62f*s,.163f,end*.91f),V(.05f,.656f,1.19f),.02f);
                        bay.Beam(Bronze,V(1.55f*s,-1.18f,end*1.92f),V(1.55f*s,1.18f,end*1.92f),.064f);
                    }
                    bay.Plate(Black,V(-1.52f*s,-.08f,.63f),V(.073f,2.04f,1.1f),.024f);
                    bay.Plate(Ice,V(-1.57f*s,.94f,.63f),V(.05f,.056f,.84f),.016f);
                    frame.Part($"Dormitory{s}_{deck}_{block}",V(s*3.1f,1.56f+deck*2.465f,-2.31f+block*4.28f),bay);
                }
                var deckTop=new PanelMesh();
                deckTop.Plate(Ink,Vector3.zero,V(3.21f,.18f,8.63f),.17f);
                deckTop.Plate(Ivory,V(0,.122f,0),V(2.89f,.114f,8.29f),.23f);
                for(int j=0;j<8;j++) deckTop.Plate(Slate,V(0,.2f,-3.86f+j*1.07f),V(2.94f,.048f,.071f),.012f);
                deckTop.Plate(Team,V(0,.22f,2.69f),V(2.85f,.077f,1.37f),.084f);
                Crest(deckTop,V(0,.287f,2.69f),1.36f);
                Vent(deckTop,V(0,.266f,-.09f),2.09f,2.26f,11);
                Turbine(deckTop,V(0,.271f,-2.71f),1,38+s*2);
                frame.Part("Roof"+s,V(3.1f*s,5.32f,-.17f),deckTop);
                var walkway=new PanelMesh();
                walkway.Plate(Steel,Vector3.zero,V(.904f,.106f,6.22f),.046f);
                Installations.Catwalk(walkway,V(-.402f*s,.06f,-3.03f),6.06f);
                for(int i=0;i<4;i++)
                    walkway.Beam(Ink,V(s*.34f,-.77f,-2.86f+i*1.91f),V(-s*.312f,0,-2.86f+i*1.91f),.058f);
                frame.Part("Gallery"+s,V(1.187f*s,2.8f,.2f),walkway);
            }
            var rear=new PanelMesh();
            rear.Plate(Slate,Vector3.zero,V(3.23f,5.01f,2.82f),.17f);
            rear.Plate(Black,V(0,-1.24f,1.38f),V(2.69f,2.44f,.13f),.03f);
            rear.Plate(Glass,V(0,1.36f,1.411f),V(2.81f,.89f,.116f),.03f);
            rear.Plate(Team,V(0,2.56f,0),V(3.11f,.17f,2.89f),.14f);
            Crest(rear,V(0,2.68f,0),1.53f);
            frame.Part("Command",V(0,2.85f,-3.06f),rear);
            var gate=new PanelMesh();
            for(int j=0;j<9;j++)
                gate.Plate(j==3?Team:Ink,V(0,-.136f-.256f*j,0),V(2.57f,.243f,.129f),.026f);
            foreach(int s in Sides) gate.Plate(Gold,V(s*.54f,-1.106f,.075f),V(1.26f,.083f,.054f),.017f,roll:s*24);
            frame.Part("BlastDoor",V(0,2.69f,-1.46f),gate);
            var porch=new PanelMesh();
            porch.Plate(Slate,Vector3.zero,V(3.53f,.34f,1.332f),.16f);
            porch.Plate(Ivory,V(0,.177f,0),V(3.32f,.11f,1.18f),.13f);
            foreach(int s in Sides)
            {
                porch.Plate(Ink,V(s*1.539f,-1.248f,0),V(.211f,2.61f,.43f),.041f);
                porch.Plate(Amber,V(s*1.539f,-.87f,.224f),V(.082f,1.21f,.056f),.014f);
                porch.Plate(Team,V(s*.86f,.256f,0),V(.683f,.069f,1.146f),.053f,yaw:18);
            }
            frame.Part("Checkpoint",V(0,2.926f,3.925f),porch);
        }
    }
}
