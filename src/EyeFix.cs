using System;
using System.Collections.Generic;
using UnityEngine;

namespace KKAutoFit
{
    // Some head mods keep the sclera and liner on cf_O_face, outside the
    // SetRenderQueue_Custom renderers switched by ChaForegroundComponent.
    // Only repair that specific mix of foreground and normal eye queues.
    internal sealed class EyeFix
    {
        struct Slot
        {
            internal Renderer Owner;
            internal int Index, Before, After;
            internal Material Source, Copy;
            internal Shader Shader;
            internal Color Tint;
            internal Texture Texture;
            internal Vector2 Scale,Offset;
        }
        readonly List<Slot> changes=new List<Slot>();
        readonly List<Slot> pending=new List<Slot>();
        readonly string whiteShader,irisShader;
        GameObject head;
        bool external;
        internal string Status="";

        internal EyeFix() : this("Shader Forge/toon_eyew_lod0","Shader Forge/toon_eye_lod0") { }
        internal EyeFix(string white,string iris) { whiteShader=white;irisShader=iris; }

        static string Key(Material m)
        {
            const string suffix=" (Instance)";
            string name=m.name;
            return name.EndsWith(suffix,StringComparison.Ordinal) ? name.Substring(0,name.Length-suffix.Length) : name;
        }
        static bool Foreground(ChaControl c)
        {
            if(!c || c.chaFile==null || c.chaFile.custom==null || c.fileFace==null) return false;
            byte mode=c.fileFace.foregroundEyes;
            if(mode!=0) return mode==2;
            var settings=Manager.Config.EtcData;
            return settings==null || settings.ForegroundEyes;
        }
        static bool Owned(Slot s)
        {
            if(!s.Owner || !s.Copy || s.Copy.renderQueue!=s.After || !s.Source ||
               s.Source.renderQueue!=s.Before || s.Copy.shader!=s.Shader || s.Source.shader!=s.Shader) return false;
            var mats=s.Owner.sharedMaterials;
            return s.Index<mats.Length && mats[s.Index]==s.Copy;
        }
        // The game can update the original while MaterialEditor edits the live
        // copy. Follow each source property only while the copy still matches
        // its last value. Never write through to a shared source material.
        static bool Sync(ref Slot s)
        {
            Material copy=s.Copy,source=s.Source;
            bool follow=source && source.shader==s.Shader,edited=false;
            if(copy.HasProperty("_Color"))
            {
                Color tint=follow?source.color:s.Tint;
                if(tint!=s.Tint && copy.color==s.Tint)copy.color=tint;
                s.Tint=tint;
                edited=copy.color!=tint;
            }
            if(copy.HasProperty("_MainTex"))
            {
                Texture texture=follow?source.mainTexture:s.Texture;
                Vector2 scale=follow?source.mainTextureScale:s.Scale,offset=follow?source.mainTextureOffset:s.Offset;
                if(texture!=s.Texture && copy.mainTexture==s.Texture)copy.mainTexture=texture;
                if(scale!=s.Scale && copy.mainTextureScale==s.Scale)copy.mainTextureScale=scale;
                if(offset!=s.Offset && copy.mainTextureOffset==s.Offset)copy.mainTextureOffset=offset;
                s.Texture=texture;s.Scale=scale;s.Offset=offset;
                edited|=copy.mainTexture!=texture || copy.mainTextureScale!=scale || copy.mainTextureOffset!=offset;
            }
            return edited;
        }
        static void Restore(Slot s)
        {
            if(!s.Copy) return;
            if(s.Owner)
            {
                var mats=s.Owner.sharedMaterials;
                if(s.Index<mats.Length && mats[s.Index]==s.Copy)
                {
                    if(s.Copy.renderQueue==s.After && s.Copy.shader==s.Shader)
                    {
                        if(s.Source && !Sync(ref s))
                        {
                            mats[s.Index]=s.Source;
                            s.Owner.sharedMaterials=mats;
                        }
                        else s.Copy.renderQueue=s.Source?s.Source.renderQueue:s.Before;
                    }
                }
                if(Array.IndexOf(mats,s.Copy)>=0)
                {
                    // An edited or moved copy is still in use. Allow Unity to
                    // unload it after that renderer eventually releases it.
                    if(s.Copy.hideFlags==HideFlags.DontSave)s.Copy.hideFlags&=~HideFlags.DontUnloadUnusedAsset;
                    return;
                }
            }
            UnityEngine.Object.Destroy(s.Copy);
        }
        internal void Reset()
        {
            foreach(var s in changes) Restore(s);
            changes.Clear();pending.Clear();
            head=null;external=false;Status="";
        }

        readonly List<Renderer> renderers=new List<Renderer>(32);

        // Called on the controller's existing, throttled character check.
        internal void Tick(ChaControl c)
        {
            if(!Foreground(c) || !c.objHead || !c.objHead.activeInHierarchy) { Reset();return; }
            if(head!=c.objHead) { Reset();head=c.objHead; }
            if(external) return;
            for(int k=0;k<changes.Count;k++)
            {
                var s=changes[k];
                if(!Owned(s))
                {
                    Reset();head=c.objHead;external=true;
                    Status="眼部材质已被修改，保留外部设置";return;
                }
                Sync(ref s);
                changes[k]=s;
            }

            try
            {
                head.GetComponentsInChildren<Renderer>(false,renderers);
                CheckQueues();
            }
            finally { renderers.Clear(); }
        }
        void CheckQueues()
        {
            bool iris=false,conflict=false,white=false;
            pending.Clear();
            // Read shared slots first. Never touch renderer.materials during
            // discovery, as that implicitly instantiates every face material.
            if(renderers.Count>128) { Reset();return; }
            foreach(var r in renderers)
            {
                if(!r || !r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                var materials=r.sharedMaterials;
                if(materials.Length>64) { Reset();return; }
                for(int i=0;i<materials.Length;i++)
                {
                    var m=materials[i];
                    if(!m || !m.shader) continue;
                    string key=Key(m);
                    int queue=m.renderQueue,target;
                    if(key=="cf_m_hitomi_00")
                    {
                        if(m.shader.name==irisShader && queue==2474) iris=true;
                        else conflict=true;
                        continue;
                    }
                    if(m.shader.name!=whiteShader) continue;
                    if(key=="cf_m_sirome_00" && queue==2901) { white=true;target=2472; }
                    else if((key=="cf_m_eyeline_00_up" || key=="cf_m_eyeline_00_down") && queue==2903) target=2474;
                    else if(key=="cf_m_eyeline_kage" && queue==2902) target=2473;
                    else continue;
                    if(changes.Count!=0) continue;
                    if(pending.Count>=16) { pending.Clear();return; }
                    pending.Add(new Slot {Owner=r,Index=i,Source=m,Before=queue,After=target});
                }
            }
            if(!iris || conflict) { Reset();return; }
            if(changes.Count>0) return;
            if(!white) { pending.Clear();return; }
            try
            {
                for(int i=0;i<pending.Count;i++)
                {
                    var s=pending[i];
                    var mats=s.Owner.sharedMaterials;
                    s.Shader=s.Source.shader;
                    if(s.Source.HasProperty("_Color"))s.Tint=s.Source.color;
                    if(s.Source.HasProperty("_MainTex"))
                    {
                        s.Texture=s.Source.mainTexture;
                        s.Scale=s.Source.mainTextureScale;
                        s.Offset=s.Source.mainTextureOffset;
                    }
                    s.Copy=new Material(s.Source);
                    s.Copy.hideFlags=HideFlags.DontSave;
                    changes.Add(s);
                    s.Copy.name=s.Source.name;
                    s.Copy.renderQueue=s.After;
                    mats[s.Index]=s.Copy;
                    s.Owner.sharedMaterials=mats;
                }
                Status="已修复眼白遮挡瞳孔，临时调整 "+changes.Count+" 个材质槽";
            }
            catch { Reset();throw; }
            finally { pending.Clear(); }
        }
    }
}
