using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Strategy.Buildings;

public static partial class BattlefieldMapsBuilder
{
    [MenuItem("Strategy/Battlefield/Render landscape gallery")]
    public static void LandscapeGallery()
    {
        const int h=560,w=768,detail=1000,edge=8;
        var sheet=new Texture2D(w+detail+edge,h*4+edge*3,TextureFormat.RGB24,false);
        sheet.hideFlags=HideFlags.HideAndDontSave;
        sheet.SetPixels32(Enumerable.Repeat(new Color32(18,24,25,255),sheet.width*sheet.height).ToArray());
        var last=RenderTexture.active;
        try
        {
            for(int i=0;i<Specs.Length;i++)
            {
                var s=Specs[i];
                EditorSceneManager.OpenScene(s.Path);
                var cam=GameObject.Find("Main Camera").GetComponent<Camera>();
                cam.enabled=false;
                cam.clearFlags=CameraClearFlags.SolidColor;
                cam.backgroundColor=new Color(.07f,.09f,.1f);
                cam.farClipPlane=600;
                var root=GameObject.Find("BattlefieldGenerated");
                var houses=root.GetComponentsInChildren<BattlefieldInterior>();
                var target=houses.OrderBy(b=>b.name.StartsWith(new[]{"Clinic","Substation","TransitHall","Warehouse"}[i])?0:1)
                    .ThenBy(b=>b.transform.position.sqrMagnitude).Select(b=>b.transform.position).FirstOrDefault();
                if(HasRiver(s))target=new Vector3(RiverCenter(12),0,12);
                var y=(3-i)*(h+edge);
                cam.orthographic=true;
                cam.orthographicSize=Mathf.Max(s.Depth,s.Width*h/w)*.54f;
                cam.transform.SetPositionAndRotation(Vector3.up*260,Quaternion.Euler(90,0,0));
                bool fog=RenderSettings.fog;
                RenderSettings.fog=false;
                Draw(w,0);
                RenderSettings.fog=fog;
                cam.orthographic=false;
                cam.transform.rotation=Quaternion.Euler(40,target.x>0?-32:32,0);
                cam.transform.position=target-cam.transform.forward*(HasRiver(s)?33:26);
                Draw(detail,w+edge);
                void Draw(int width,int x)
                {
                    var rt=RenderTexture.GetTemporary(width,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,2);
                    cam.targetTexture=rt;
                    cam.aspect=width/(float)h;
                    if(i==0 && x==0) cam.Render();
                    cam.Render();
                    RenderTexture.active=rt;
                    sheet.ReadPixels(new Rect(0,0,width,h),x,y,false);
                    cam.targetTexture=null;
                    RenderTexture.active=last;
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
            sheet.Apply();
            Directory.CreateDirectory("Logs");
            File.WriteAllBytes("Logs/BattlefieldGallery.png",sheet.EncodeToPNG());
        }
        finally { Object.DestroyImmediate(sheet);RenderTexture.active=last; }
    }
}
