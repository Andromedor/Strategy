using Strategy.Data;
using UnityEngine;
using static Strategy.Art.Editor.Enamel;
using static Strategy.Art.Editor.Frame;

namespace Strategy.Art.Editor
{
    internal static class SpecialistKit
    {
        private static readonly Color32 ArmourMetal = new(49,54,58,170);
        private static readonly Color32 DarkAlloy = new(35,39,44,170);
        internal static void Armour(PanelMesh p,InfantryArm arm)
        {
            bool heavy=arm==InfantryArm.Launcher || arm==InfantryArm.Glaive;
            for(int i=0;i<3;i++)
                p.Plate(i==1?ArmourMetal:DarkAlloy,V(0,.18f+i*.05f,.107f+i*.024f),V(.204f+i*.03f,.061f,.06f),.019f,1.1f,pitch:14);
            foreach (int s in Sides)
            {
                p.Plate(ArmourMetal,V(s*.086f,.366f,.133f),V(.154f,.145f,.074f),.031f,.84f,roll:-s*17);
                p.Beam(Gold,V(0,.33f,.182f),V(s*.142f,.429f,.159f),.006f);
                p.Plate(heavy?Team:Bronze,V(s*.087f,.345f,-.092f),V(.077f,.251f,.079f),.012f);
                if(arm==InfantryArm.Launcher)
                {
                    p.Beam(Slate,V(s*.09f,.025f,-.15f),V(s*.09f,.579f,-.15f),.076f,sides:14);
                    p.Beam(Black,V(s*.09f,.486f,-.15f),V(s*.09f,.545f,-.15f),.081f);
                    p.Beam(Gold,V(s*.09f,.53f,-.15f),V(s*.09f,.538f,-.15f),.083f);
                }
            }
            p.Plate(Gold,V(0,.39f,.19f),V(.029f,.143f,.018f),.008f,.65f);
            if(arm==InfantryArm.Marksman)
            {
                p.Spindle(Team,20,new(.161f,.439f,.139f,.045f),new(.12f,.541f,.113f,.055f));
                int start=p.VertexCount;
                p.Tress(Team,V(.11f,.49f,-.04f),V(.25f,.36f,-.23f),V(.22f,-.29f,-.45f),.063f);
                p.MarkCloth(start,.48f,-.29f,1.3f);
            }
        }

        internal static void Helmet(Frame frame,Transform chest,InfantryArm role)
        {
            var p=new PanelMesh();
            p.Spindle(Black,18,new(.063f,-.131f,.081f,.039f),new(.099f,-.057f,.11f,.013f),
                new(.115f,.065f,.117f,0),new(.09f,.122f,.103f,-.013f),new(.047f,.14f,.059f,0));
            p.Spindle(Glass,18,new(.107f,-.047f,.13f,.019f),new(.119f,.056f,.129f,.012f));
            p.Spindle(ArmourMetal,18,new(.128f,.038f,.147f,0),new(.113f,.119f,.109f,-.024f),new(.073f,.157f,.077f,-.024f));
            bool lancer=role==InfantryArm.Glaive;
            foreach(int s in Sides)
            {
                p.Beam(Slate,V(.096f*s,-.048f,0),V(.125f*s,.048f,-.013f),.039f);
                p.Beam(lancer?Amber:Ice,V(0,.002f,.152f),V(s*.082f,.021f,.119f),.009f,.004f);
                p.Plate(Bronze,V(.053f*s,-.082f,.106f),V(.021f,.086f,.038f),.006f,.45f,roll:-22*s);
                if(lancer) p.Beam(ArmourMetal,V(.086f*s,.057f,-.04f),V(.112f*s,.205f,-.126f),.019f,.005f,8);
                else p.Plate(Team,V(s*.075f,.104f,.065f),V(.055f,.031f,.122f),.01f,pitch:22);
            }
            frame.Part("Optics",V(0,.638f,.099f),p,chest);
        }

        internal static void Mask(PanelMesh p)
        {
            p.Spindle(Black,22,new(.059f,-.138f,.079f,.044f),new(.089f,-.071f,.107f,.028f),new(.096f,-.029f,.114f,.018f));
            foreach(int s in Sides)
            {
                p.Beam(Black,V(s*.016f,-.003f,.116f),V(s*.053f,.002f,.105f),.006f,.004f);
                p.Beam(new Color32(184,181,170,250),V(s*.024f,-.003f,.114f),V(s*.049f,.001f,.105f),.0055f,.003f,8);
                p.Beam(Glass,V(s*.034f,-.002f,.115f),V(s*.034f,-.002f,.120f),.006f,.004f,9);
                p.Beam(Bronze,V(s*.019f,-.121f,.116f),V(s*.085f,-.036f,.08f),.004f);
            }
        }

        internal static void Faulds(Frame frame,float hip)
        {
            var p=new PanelMesh();
            p.Spindle(Black,18,new(hip+.021f,-.09f,.134f,0),new(hip+.002f,.054f,.116f,0));
            foreach(int s in Sides)
            {
                p.Plate(ArmourMetal,V(s*.177f,-.043f,0),V(.061f,.226f,.201f),.026f,.91f,roll:14*s);
                p.Plate(Bronze,V(s*.2f,-.117f,0),V(.061f,.017f,.193f),.012f,roll:14*s);
                p.Plate(Black,V(s*.08f,-.107f,-.138f),V(.152f,.308f,.052f),.015f,.82f,pitch:12);
            }
            // Рухливий текстильний клапан під твердими бронепластинами.
            int clothStart=p.VertexCount;
            p.Tress(new Color32(48,48,55,245),V(0,.05f,-.115f),V(-.04f,-.1f,-.18f),V(.025f,-.34f,-.20f),.065f);
            p.MarkCloth(clothStart,.045f,-.34f,.75f);
            frame.Part("Coat",V(0,.986f,0),p);
        }

        internal static Transform Blade(Frame frame,Transform pivot,InfantryArm role)
        {
            var p=new PanelMesh();
            bool pole=role==InfantryArm.Glaive;
            float guard=pole?.89f:.26f, length=pole?.68f:1.08f;
            p.Beam(Ink,V(0,0,pole?-.57f:-.1f),V(0,0,guard),.024f,.021f,12);
            for(int i=0;i<13;i++)
                p.Beam(i%3==0?Gold:Slate,V(0,0,-.086f+i*.026f),V(0,0,-.074f+i*.026f),.026f);
            p.Beam(Gold,V(0,0,guard-.012f),V(0,0,guard+.015f),.077f,.063f,14);
            p.Blade(guard,length,pole);
            if(pole)
            {
                p.Beam(Bronze,V(0,0,-.63f),V(0,0,-.53f),.008f,.035f);
                p.Beam(Ink,V(0,0,guard-.09f),V(0,-.101f,guard+.32f),.048f,.006f);
            }
            Hands(p,.008f,.202f);
            var weapon=frame.Part("Rifle",V(-.06f,-.227f,.149f),p,pivot);
            weapon.name="Weapon";
            Child(weapon,"Grip1",V(.01f,0,.008f));
            Child(weapon,"Grip-1",V(-.01f,0,.202f));
            Child(weapon,"Muzzle",V(0,.12f,guard+length));
            weapon.localRotation=Quaternion.Euler(pole?-14:16,pole?19:44,0);
            return weapon;
        }

        internal static Transform Launcher(Frame frame,Transform pivot)
        {
            var p=new PanelMesh();
            p.Beam(Ceramic,V(0,0,-.56f),V(0,0,.787f),.082f,.092f,18);
            foreach(float z in new[]{-.55f,-.37f,.08f,.41f,.72f})
            {
                p.Beam(Black,V(0,0,z),V(0,0,z+.074f),.114f,.11f,12);
                p.Beam(Bronze,V(0,0,z+.064f),V(0,0,z+.072f),.116f,sides:12);
            }
            p.Beam(Black,V(0,0,.78f),V(0,0,.8f),.095f);
            p.Plate(Ink,V(-.086f,.031f,.203f),V(.17f,.15f,.309f),.028f,.84f);
            p.Beam(Slate,V(-.113f,.052f,.245f),V(-.113f,.052f,.385f),.061f);
            p.Beam(Glass,V(-.113f,.052f,.385f),V(-.113f,.052f,.391f),.045f);
            foreach(float z in new[]{.167f,.41f}) p.Plate(Black,V(0,-.117f,z),V(.048f,.2f,.06f),.009f);
            var weapon=frame.Part("Rifle",V(.057f,.101f,-.039f),p,pivot);
            weapon.name="Weapon";
            Child(weapon,"Grip1",V(.012f,-.168f,.167f));
            Child(weapon,"Grip-1",V(-.034f,-.15f,.41f));
            Child(weapon,"Muzzle",V(0,0,.803f));
            return weapon;
        }

        private static void Hands(PanelMesh p,float right,float left)
        {
            foreach(float z in new[]{right,left})
                for(int i=0;i<4;i++)
                    p.Beam(Black,V(0,0,z+i*.016f-.032f),V(0,0,z+i*.016f-.017f),.038f);
        }
    }
}
