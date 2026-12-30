using System.Collections.Generic;
using Strategy.Maps;
using UnityEngine;

namespace Strategy.Presentation
{
    // Відбиток змінює альбедо самої поверхні. На схилах він повторює геометрію западини.
    internal sealed class CraterSoil : MonoBehaviour
    {
        readonly Queue<Vector4> _pending = new();
        Material _material;
        Texture _original;
        RenderTexture _soil;
        Texture2D _stamp;
        BattlefieldTerrain _terrain;
        bool _reset;

        internal void Bind(BattlefieldTerrain terrain)
        {
            _terrain = terrain;
            terrain.SoilChanged += Enqueue;
        }

        void Enqueue(Vector4 site)
        {
            if (site.w > 0) _pending.Enqueue(site);
            else { _pending.Clear(); _reset = true; }
        }

        static Texture2D Stamp()
        {
            const int size = 96;
            var texture = new Texture2D(size,size,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            for (int y=0; y<size; y++)
            for (int x=0; x<size; x++)
            {
                var p = new Vector2(x+.5f,y+.5f) * (2f/size) - Vector2.one;
                float grain = Mathf.PerlinNoise(x*.46f,y*.46f);
                float d = p.magnitude + .13f * (Mathf.PerlinNoise(x*.12f,y*.12f)-.5f);
                float rim = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.21f,.72f,d));
                var dirt = Color.Lerp(new Color(.085f,.061f,.046f),new Color(.56f,.39f,.24f),rim);
                dirt *= .54f + .91f * grain;
                dirt.a = .87f * Mathf.InverseLerp(1,.64f,d);
                texture.SetPixel(x,y,dirt);
            }
            texture.Apply(false,true);
            return texture;
        }

        void LateUpdate()
        {
            if (_pending.Count==0 && !_reset) return;
            if (!_soil)
            {
                _material = GetComponent<Renderer>().material;
                _original = _material.GetTexture("_BaseMap");
                if (!_original) { enabled=false; return; }
                _soil = new RenderTexture(_original.width,_original.height,0,RenderTextureFormat.ARGB32)
                    { useMipMap=true, autoGenerateMips=false, wrapMode=TextureWrapMode.Clamp };
                _material.SetTexture("_BaseMap",_soil);
                _stamp = Stamp();
                _reset = true;
            }
            var previous = RenderTexture.active;
            GL.PushMatrix();
            try
            {
                if (_reset) { Graphics.Blit(_original,_soil); _reset=false; }
                RenderTexture.active = _soil;
                var bounds = GetComponent<MeshCollider>().bounds;
                GL.LoadPixelMatrix(bounds.min.x,bounds.max.x,bounds.min.z,bounds.max.z);
                while (_pending.Count>0)
                {
                    var p = _pending.Dequeue();
                    Graphics.DrawTexture(new Rect(p.x-p.w,p.z-p.w,2*p.w,2*p.w),_stamp);
                }
                _soil.GenerateMips();
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = previous;
            }
        }

        void OnDestroy()
        {
            if (_terrain) _terrain.SoilChanged -= Enqueue;
            if (_material) Destroy(_material);
            if (_stamp) Destroy(_stamp);
            if (_soil) { _soil.Release(); Destroy(_soil); }
        }
    }
}
