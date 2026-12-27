using Strategy.Data;
using UnityEngine;
using static Strategy.Art.Editor.Enamel;

namespace Strategy.Art.Editor
{
    internal static class FieldGear
    {
        private static readonly Color32 Hide = new(56, 46, 43, 224);
        private static readonly Color32 Webbing = new(58, 57, 62, 245);

        // Кріплення рухаються разом із корпусом. Силует спорядження зберігає початковий фах після обміну зброєю.
        internal static void Add(PanelMesh p, InfantryArm role, bool female)
        {
            foreach (int s in Sides)
            {
                float x = s * (female ? .117f : .138f);
                p.Beam(Webbing, V(s*.075f,.106f,-.082f), V(x,.425f,-.039f), .016f, .021f, 6);
                p.Beam(Webbing, V(x,.425f,-.039f), V(x,.469f,.018f), .021f, .017f, 6);
                p.Beam(Gold, V(x,.455f,-.004f), V(x,.462f,.005f), .021f, sides:6);
                Pouch(p, s, role == InfantryArm.Marksman || role == InfantryArm.Launcher);
            }

            switch (role)
            {
                case InfantryArm.Launcher:
                    CanisterRack(p);
                    break;
                case InfantryArm.Glaive:
                    GuardMantle(p);
                    break;
                case InfantryArm.Sabre:
                    Scabbard(p);
                    break;
                case InfantryArm.Marksman:
                    OpticsCase(p);
                    break;
                default:
                    Radio(p, female);
                    break;
            }
        }

        private static void Pouch(PanelMesh p, int s, bool tall)
        {
            float h = tall ? .127f : .09f;
            var at = V(s*.108f,.081f,.092f);
            p.Plate(Hide, at, V(.068f,h,.055f), .012f, .89f, yaw:s*38);
            p.Plate(Webbing, at + V(s*.011f,h*.23f,.014f), V(.069f,h*.43f,.043f),
                .011f, 1.04f, yaw:s*38);
            p.Beam(Bronze, at + V(s*.021f,.009f,.028f), at + V(s*.027f,.009f,.035f), .008f, sides:6);
        }

        private static void Emblem(PanelMesh p, Vector3 at)
        {
            p.Plate(Gold, at, V(.031f,.031f,.008f), .002f, roll:45);
            foreach (int s in Sides)
            {
                p.Beam(Gold, at + V(.023f*s,0,0), at + V(.084f*s,.04f,0), .007f, .002f, 5);
                p.Beam(Silver, at + V(.018f*s,-.015f,0), at + V(.062f*s,.009f,0), .005f, .002f, 5);
            }
        }

        private static void Radio(PanelMesh p, bool female)
        {
            float top = female ? .303f : .393f;
            p.Plate(Black, V(0,(top+.105f)*.5f,-.114f), V(.203f,top-.105f,.099f), .034f, .85f);
            p.Plate(Ink, V(0,.204f,-.16f), V(.186f,.155f,.039f), .012f, .96f);
            p.Plate(Team, V(0,.216f,-.181f), V(.18f,.071f,.007f), .003f, .95f);
            Emblem(p, V(0,.209f,-.187f));
            float sign = female ? -1 : 1;
            Vector3 basePoint = V(sign*.072f,top-.043f,-.123f);
            p.Beam(Bronze, basePoint, basePoint+V(.012f*sign,.065f,0), .021f,.011f,7);
            p.Beam(Steel, basePoint+V(.012f*sign,.065f,0), V(sign*.188f,top+.273f,-.193f), .005f,.002f,5);
            if (!female)
            {
                for (int j=0; j<4; j++)
                    p.Plate(Slate, V(0,.296f+j*.021f,-.165f), V(.133f,.008f,.016f), .003f);
            }
        }

        private static void Scabbard(PanelMesh p)
        {
            Vector3 mouth = V(-.208f,.117f,-.126f);
            Vector3 end = V(-.352f,-.531f,-.955f);
            Vector3 Point(float t) => Vector3.Lerp(mouth,end,t) + V(0,-.073f*t*(1-t),0);
            p.Beam(Hide, V(-.126f,.1f,-.07f), Point(.016f), .025f,.019f,6);
            p.Beam(Hide, V(-.072f,.093f,-.109f), Point(.133f), .019f,.012f,6);
            for (int j=0; j<4; j++)
                p.Beam(Black, Point(j*.25f), Point((j+1)*.25f), .041f-j*.004f, .037f-j*.004f,8);
            p.Beam(Gold, Point(0), Point(.026f), .047f,.044f,8);
            p.Beam(Team, Point(.027f), Point(.135f), .043f,.041f,8);
            p.Beam(Bronze, Point(.135f), Point(.152f), .044f,.041f,8);
            p.Beam(Gold, Point(.925f), end, .029f,.021f,8);
            int ribbon = p.VertexCount;
            p.Tress(Team, Point(.134f), V(-.288f,-.069f,-.27f), V(-.358f,-.267f,-.281f), .019f);
            p.MarkCloth(ribbon,Point(.134f).y,-.267f,.7f);
        }

        private static void OpticsCase(PanelMesh p)
        {
            var bottom = V(-.131f,.067f,-.156f);
            var top = V(-.141f,.471f,-.126f);
            Vector3 Point(float t) => Vector3.Lerp(bottom,top,t);
            p.Beam(Black, bottom, top, .055f,.046f,10);
            foreach (float t in new[] {.13f,.73f})
            {
                p.Beam(Hide, Point(t), Point(t+.083f), .059f,.057f,10);
                p.Beam(Bronze, Point(t), Point(t+.015f), .061f,sides:10);
            }
            p.Beam(Team, Point(.86f), top, .054f,.056f,10);
            p.Beam(Ink, top, top+V(0,.025f,0), .058f,.049f,10);
            p.Beam(Glass, top+V(0,.025f,0), top+V(0,.029f,0), .036f,sides:10);
        }

        private static void CanisterRack(PanelMesh p)
        {
            foreach (int s in Sides)
            {
                var cap = V(s*.09f,.58f,-.15f);
                p.Beam(Black, cap, cap+V(0,.016f,0), .077f,.064f,14);
                p.Arc(Team, cap+V(0,.019f,0), .058f,.021f,.007f,count:14);
                p.Beam(Amber, cap+V(0,.017f,0), cap+V(0,.022f,0), .013f,sides:7);
                foreach (float y in new[] {.117f,.392f})
                    p.Beam(Ink, V(.09f*s,y,-.15f), V(.09f*s,y+.036f,-.15f), .081f,sides:12);
            }
            p.Plate(Black, V(0,.269f,-.219f), V(.214f,.331f,.036f), .017f, .94f);
            p.Plate(Team, V(0,.281f,-.24f), V(.195f,.095f,.012f), .005f);
            Emblem(p, V(0,.274f,-.247f));
        }

        private static void GuardMantle(PanelMesh p)
        {
            p.Plate(Black, V(0,.285f,-.125f), V(.219f,.294f,.087f), .035f,1.29f);
            foreach (int s in Sides)
            {
                var foot = V(s*.073f,.208f,-.147f);
                var tip = V(s*.238f,.553f,-.208f);
                p.Beam(Ink, foot, tip, .061f,.012f,6);
                p.Beam(Team, foot+V(0,0,-.051f), tip+V(0,0,-.01f), .021f,.006f,5);
                p.Beam(Gold, Vector3.Lerp(foot,tip,.885f), tip, .02f,.013f,6);
                p.Beam(Slate, V(.033f*s,.136f,-.143f), V(.119f*s,.378f,-.17f), .015f,.022f,6);
            }
            Emblem(p,V(0,.286f,-.174f));
        }
    }
}
