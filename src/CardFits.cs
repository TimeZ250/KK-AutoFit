using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace KKAutoFit
{
    // A character has two independent shoes per coordinate. Standalone outfit
    // cards always store the two slots at index zero, even when exported from #7.
    internal static class CardFits
    {
        const int Version=1, MaxSlots=128;
        const string Field="fits";
        internal static bool Available { get; private set; }

        internal sealed class Fit
        {
            internal string Shoe,Values;
            internal bool Manual,Flat,Paired,Plate,Override;
            internal bool Pending { get { return Values==null; } }
            internal string Line(int index)
            {
                int flags=(Manual?1:0)|(Flat?2:0)|(Paired?4:0)|(Plate?8:0)|(Override?16:0);
                return index.ToString(CultureInfo.InvariantCulture)+"|"+Shoe+"|"+
                    flags.ToString(CultureInfo.InvariantCulture)+"|"+Values;
            }
            internal static Fit Parse(string line,out int index)
            {
                index=-1;
                if(line.Length>340) return null;
                string[] v=line.Split('|');
                int bits;
                if(v.Length!=4 || (v[1].Length!=45 && v[1].Length!=89) ||
                    (v[1][0]!='H' && v[1][0]!='L') || !Number(v[0],out index) || index>=MaxSlots ||
                    !Number(v[2],out bits) || bits>31 || v[3].Length>220) return null;
                Pose p;ShoeTrim t;bool norm;
                // A valid manual height can exceed the normalized range on a
                // short rig. StoreProfile then stores the absolute height.
                if(!ShoeTrim.Read(v[3],out p,out t,out norm) || !p.Valid) return null;
                var fit=new Fit { Shoe=v[1],Values=v[3],Manual=(bits&1)!=0,Flat=(bits&2)!=0,
                                  Paired=(bits&4)!=0,Plate=(bits&8)!=0,Override=(bits&16)!=0 };
                if(fit.Manual ? (fit.Flat || fit.Paired) :
                    (!norm || fit.Plate || !t.Neutral || p.Leg!=0 || p.Height<-.002f || (fit.Paired && fit.Flat)
                    || !ShoeCache.Reusable(p,fit.Flat))) return null;
                return fit;
            }
            static bool Number(string s,out int n)
            {
                return int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out n) && n>=0;
            }
        }

        // A digest avoids serializing names, paths, instance IDs or raw meshes.
        // Use the original mesh before any of the temporary repairs are displayed.
        internal static string Fingerprint(ChaControl c,int slot,string key,string mounts,SkinnedMeshRenderer[] meshes)
        {
            var text=new StringBuilder(key);
            foreach(var r in meshes)
            {
                if(!r || !r.enabled || !r.sharedMesh) continue;
                var m=r.sharedMesh;
                var size=m.bounds.size;
                text.AppendFormat(CultureInfo.InvariantCulture,"/{0},{1},{2},{3}",
                    m.subMeshCount,Mathf.RoundToInt(size.x*10000f),
                    Mathf.RoundToInt(size.y*10000f),Mathf.RoundToInt(size.z*10000f));
            }
            string asset="";
            var info=c.infoClothes[slot];
            string bundle=info.GetInfo(ChaListDefine.KeyType.MainAB);
            string prefab=info.GetInfo(ChaListDefine.KeyType.MainData);
            if(!string.IsNullOrEmpty(bundle) && !string.IsNullOrEmpty(prefab) && bundle!="0" && prefab!="0")
                asset=bundle+"\n"+prefab+"\n"+mounts;
            using(var hash=new SHA256Managed())
            {
                string model=Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())));
                return (c.hiPoly?"H":"L")+model+(asset.Length==0?"":Convert.ToBase64String(
                    hash.ComputeHash(Encoding.UTF8.GetBytes(asset))));
            }
        }
        internal static bool Matches(string a,string b)
        {
            if(string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))return false;
            if(a==b)return true;
            // A low-poly NPC cannot match Maker's vertex counts. Only across
            // LODs, accept the same resource, prefab and accessory mounts.
            return a.Length==89 && b.Length==89 && a[0]!=b[0] &&
                   string.CompareOrdinal(a,45,b,45,44)==0;
        }

        sealed class State
        {
            internal readonly WeakReference Owner;
            internal readonly Dictionary<int,Fit> Fits=new Dictionary<int,Fit>();
            internal bool Changed,Future;
            internal State(ChaFile file) { Owner=new WeakReference(file); }
        }
        static readonly List<State> states=new List<State>();
        static readonly List<WeakReference> sources=new List<WeakReference>();
        static readonly List<WeakReference> loadedOutfits=new List<WeakReference>();
        static readonly List<Action> unsubscribe=new List<Action>();
        static MethodInfo readCard,writeCard,readOutfit,writeOutfit;
        static FieldInfo version,data;
        internal static void Init(Harmony harmony)
        {
            try
            {
                var api=GameContext.PluginType("com.bepis.bepinex.extendedsave","ExtensibleSaveFormat.ExtendedSave");
                if(api==null)return;
                readCard=api.GetMethod("GetExtendedDataById",new Type[]{typeof(ChaFile),typeof(string)});
                readOutfit=api.GetMethod("GetExtendedDataById",new Type[]{typeof(ChaFileCoordinate),typeof(string)});
                if(readCard==null || readOutfit==null)return;
                Type block=readCard.ReturnType;
                writeCard=api.GetMethod("SetExtendedDataById",new Type[]{typeof(ChaFile),typeof(string),block});
                writeOutfit=api.GetMethod("SetExtendedDataById",new Type[]{typeof(ChaFileCoordinate),typeof(string),block});
                version=block.GetField("version");data=block.GetField("data");
                if(writeCard==null || writeOutfit==null || version==null || data==null ||
                    version.FieldType!=typeof(int) || data.FieldType!=typeof(Dictionary<string,object>))return;
                Hook(api,"CardBeingLoaded","CardLoaded");
                Hook(api,"CoordinateBeingLoaded","OutfitLoaded");
                Hook(api,"CardBeingSaved","SaveCard");
                Hook(api,"CoordinateBeingSaved","SaveOutfit");
                harmony.Patch(AccessTools.Method(typeof(ChaFile),"CopyAll",new Type[]{typeof(ChaFile)}),
                              prefix:new HarmonyMethod(typeof(CardFits),"BeforeCopy"));
                harmony.Patch(AccessTools.Method(typeof(ChaFile),"CopyCoordinate",new Type[]{typeof(ChaFileCoordinate[])}),
                              postfix:new HarmonyMethod(typeof(CardFits),"Copied"));
                harmony.Patch(AccessTools.Method(typeof(ChaFile),"AssignCoordinate",
                              new Type[]{typeof(ChaFileDefine.CoordinateType),typeof(ChaFileCoordinate)}),
                              postfix:new HarmonyMethod(typeof(CardFits),"Assigned"));
                Available=true;
            }
            catch(Exception e) { Close();FitPlugin.Warn(e); }
        }
        static void Hook(Type type,string name,string target)
        {
            var ev=type.GetEvent(name);
            if(ev==null)throw new MissingMemberException(type.FullName,name);
            var handler=Delegate.CreateDelegate(ev.EventHandlerType,AccessTools.Method(typeof(CardFits),target));
            ev.AddEventHandler(null,handler);
            unsubscribe.Add(delegate { ev.RemoveEventHandler(null,handler); });
        }
        internal static void Close()
        {
            Available=false;
            foreach(var action in unsubscribe)try { action(); } catch(Exception e) { FitPlugin.Warn(e); }
            unsubscribe.Clear();states.Clear();sources.Clear();loadedOutfits.Clear();
        }


        static object Get(object owner)
        {
            return (owner is ChaFile?readCard:readOutfit).Invoke(null,new object[]{owner,FitPlugin.Id});
        }
        static void Put(object owner,object block)
        {
            (owner is ChaFile?writeCard:writeOutfit).Invoke(null,new object[]{owner,FitPlugin.Id,block});
        }
        static bool Decode(object block,Dictionary<int,Fit> fits,int count)
        {
            if(block==null)return true;
            if((int)version.GetValue(block)!=Version)return false;
            var dict=data.GetValue(block) as Dictionary<string,object>;
            object raw;
            if(dict==null || !dict.TryGetValue(Field,out raw))return true;
            var text=raw as string;
            if(text==null || text.Length>32768)return true;
            var seen=new HashSet<int>();
            foreach(string line in text.Split('\n'))
            {
                int index;
                Fit fit=Fit.Parse(line,out index);
                if(fit==null || index>=count)continue;
                if(seen.Add(index))fits.Add(index,fit);
                else fits.Remove(index);
            }
            return true;
        }
        static void Write(object target,State state,int start,int count)
        {
            if(state.Future || !state.Changed || !FitPlugin.ShareFits.Value)return;
            var prior=Get(target);
            if(prior!=null && (int)version.GetValue(prior)!=Version)return;
            var sb=new StringBuilder();
            for(int i=0;i<count && i+start<MaxSlots;i++)
            {
                Fit fit;
                if(!state.Fits.TryGetValue(i+start,out fit) || fit.Pending)continue;
                if(sb.Length>0)sb.Append('\n');
                sb.Append(fit.Line(i));
            }
            if(sb.Length==0) { if(prior!=null)Put(target,null);return; }
            var block=Activator.CreateInstance(readCard.ReturnType);
            version.SetValue(block,Version);
            data.SetValue(block,new Dictionary<string,object>{{Field,sb.ToString()}});
            Put(target,block);
        }
        static State Find(ChaFile file,bool create)
        {
            if(file==null)return null;
            for(int i=states.Count-1;i>=0;i--)
            {
                var item=states[i];
                object owner=item.Owner.Target;
                if(owner==null)states.RemoveAt(i);
                else if(ReferenceEquals(file,owner))return item;
            }
            if(!create)return null;
            var state=new State(file);
            states.Add(state);
            if(Available)try { state.Future=!Decode(Get(file),state.Fits,MaxSlots); }
            catch(Exception e){state.Future=true;FitPlugin.Warn(e);}
            return state;
        }
        internal static int Index(ChaControl c,int slot)
        {
            if(!c || c.fileStatus==null || (slot!=7 && slot!=8))return -1;
            int n=c.fileStatus.coordinateType;
            return n<0 || n>=MaxSlots/2?-1:n*2+slot-7;
        }
        internal static Fit Lookup(ChaControl c,int index,string fingerprint)
        {
            if(!c || index<0)return null;
            State state=Find(c.chaFile,Available);
            Fit fit;
            // Trying on another shoe must not claim or erase this slot's old fit.
            return state!=null && state.Fits.TryGetValue(index,out fit) && Matches(fit.Shoe,fingerprint)?fit:null;
        }
        internal static void ClearManual(ChaControl c,int index,string fingerprint)
        {
            var fit=Lookup(c,index,fingerprint);
            if(fit==null || (!fit.Manual && !fit.Override))return;
            var state=Find(c.chaFile,false);
            state.Fits.Remove(index);
            state.Changed=true;
        }
        internal static void Remember(ChaControl c,int index,Fit fit)
        {
            if(!c || index<0 || c.chaFile==null || fit==null)return;
            var state=Find(c.chaFile,true);
            state.Fits[index]=fit;
            state.Changed=true;
        }

        // LoadFileLimited loads a temporary card and only copies the requested
        // sections. Match the source array by identity, never by character name.
        static void Track(List<WeakReference> list,object item)
        {
            list.RemoveAll(delegate(WeakReference w){return !w.IsAlive || ReferenceEquals(w.Target,item);});
            if(list.Count>=12)list.RemoveAt(0);
            list.Add(new WeakReference(item));
        }
        static void Forget(ChaFile file)
        {
            states.RemoveAll(delegate(State s){return !s.Owner.IsAlive || ReferenceEquals(s.Owner.Target,file);});
        }
        static void CardLoaded(ChaFile file)
        {
            Forget(file);Track(sources,file);
        }
        static void BeforeCopy(ChaFile __0)
        {
            if(Available && __0!=null)Track(sources,__0);
        }
        static void Copied(ChaFile __instance,ChaFileCoordinate[] __0)
        {
            if(!Available || __0==null)return;
            try
            {
                ChaFile src=null;
                for(int i=sources.Count-1;i>=0;i--)
                {
                    var candidate=sources[i].Target as ChaFile;
                    if(candidate!=null && ReferenceEquals(candidate.coordinate,__0)){src=candidate;break;}
                }
                if(ReferenceEquals(src,__instance))return;
                Forget(__instance);
                object block=src==null?null:Get(src);
                if(block!=null || Get(__instance)!=null)Put(__instance,block);
                Track(sources,__instance);
            }
            catch(Exception e){FitPlugin.Warn(e);}
        }
        static void OutfitLoaded(ChaFileCoordinate outfit)
        {
            // LoadBytes is also used to switch outfits, but does not raise
            // this event. Consume each real file load exactly once.
            Track(loadedOutfits,outfit);
            var c=GameContext.MakerCharacter;
            if(!c || c.chaFile==null || c.chaFile.coordinate==null)return;
            int slot=Array.IndexOf(c.chaFile.coordinate,outfit);
            if(slot<0 && ReferenceEquals(outfit,c.nowCoordinate) && c.fileStatus!=null)slot=c.fileStatus.coordinateType;
            if(slot>=0)Import(c.chaFile,slot,outfit);
        }
        static void Assigned(ChaFile __instance,ChaFileDefine.CoordinateType __0,ChaFileCoordinate __1,bool __result)
        {
            if(Available && __result && __1!=null)Import(__instance,(int)__0,__1);
        }
        static void Import(ChaFile file,int slot,ChaFileCoordinate outfit)
        {
            if(slot<0 || slot>=MaxSlots/2 || loadedOutfits.RemoveAll(delegate(WeakReference w){
                return ReferenceEquals(w.Target,outfit);})==0)return;
            try
            {
                var state=Find(file,true);
                var fits=new Dictionary<int,Fit>();
                Decode(Get(outfit),fits,2);
                for(int i=0;i<2;i++)
                {
                    Fit fit;
                    if(fits.TryGetValue(i,out fit))state.Fits[slot*2+i]=fit;
                    else state.Fits.Remove(slot*2+i);
                }
                state.Changed=true;
            }
            catch(Exception e){FitPlugin.Warn(e);}
        }
        static void SaveCard(ChaFile file)
        {
            try
            {
                var c=GameContext.MakerCharacter;
                if(!Available || !c || !ReferenceEquals(c.chaFile,file) || file.coordinate==null)return;
                var state=Find(file,false);
                if(state!=null)Write(file,state,0,file.coordinate.Length*2);
            }
            catch(Exception e){FitPlugin.Warn(e);}
        }
        static void SaveOutfit(ChaFileCoordinate outfit)
        {
            try
            {
                var c=GameContext.MakerCharacter;
                if(!Available || !c || c.chaFile==null || c.chaFile.coordinate==null)return;
                int index=Array.IndexOf(c.chaFile.coordinate,outfit);
                if(index<0 && ReferenceEquals(c.nowCoordinate,outfit) && c.fileStatus!=null)index=c.fileStatus.coordinateType;
                if(index<0)return;
                var state=Find(c.chaFile,true);
                // Export the selected outfit even if all records came from
                // the character and no new calibration was needed.
                state.Changed=true;
                Write(outfit,state,index*2,2);
            }
            catch(Exception e){FitPlugin.Warn(e);}
        }
    }
}
