using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KKAutoFit
{
    public sealed partial class FitPlugin
    {
        ConfigEntry<KeyboardShortcut> mapPanel,mapCompare;
        FitController mapSelection,comparing;
        string mapNotice;
        float noticeUntil;

        void BindMapKeys()
        {
            mapPanel=Config.Bind("1 General","Map panel",new KeyboardShortcut(KeyCode.Backslash,KeyCode.LeftControl),ConfigText.Describe("Map panel"));
            mapCompare=Config.Bind("1 General","Map compare",new KeyboardShortcut(KeyCode.RightBracket,KeyCode.LeftControl),ConfigText.Describe("Map compare"));
        }
        internal static bool InMap()
        {
            return GameContext.MainGame &&
                SceneManager.GetSceneByName("Action").isLoaded && !SceneManager.GetSceneByName("H").isLoaded;
        }
        internal static bool CanUseMapKey(KeyboardShortcut key)
        {
            if(key.MainKey==KeyCode.None || key.MainKey==KeyCode.F8) return false;
            foreach(var mod in key.Modifiers) if(mod==KeyCode.F8) return false;
            return true;
        }
        static bool LiveOnMap(FitController actor)
        {
            return actor && actor.isActiveAndEnabled && actor.ChaControl && actor.ChaControl.loadEnd &&
                actor.ChaControl.gameObject.activeInHierarchy && actor.ChaControl.gameObject.scene.name=="Action";
        }
        // Resolve once on key-down. Never follow the list index as other NPCs spawn/despawn.
        internal static FitController PickActor(Camera camera)
        {
            if(!camera) return null;
            float best=float.MaxValue;
            FitController pick=null;
            foreach(var actor in Characters)
            {
                if(!LiveOnMap(actor) || actor.ChaControl.sex!=1) continue;
                var root=actor.ChaControl.transform;
                var foot=camera.WorldToViewportPoint(root.position+root.up*.09f);
                var body=camera.WorldToViewportPoint(root.position+root.up*1.1f);
                if(foot.z<=0 || body.z<=0 || Mathf.Min(foot.x,body.x)>1 || Mathf.Max(foot.x,body.x)<0 ||
                    Mathf.Min(foot.y,body.y)>1 || Mathf.Max(foot.y,body.y)<0) continue;
                Vector2 a=new Vector2(foot.x-.5f,foot.y-.5f), d=new Vector2(body.x-foot.x,body.y-foot.y);
                float t=Mathf.Clamp01(-Vector2.Dot(a,d)/Mathf.Max(.00001f,d.sqrMagnitude));
                float score=(a+t*d).sqrMagnitude+.0008f*foot.z;
                if(score<best) { best=score;pick=actor; }
            }
            return pick;
        }
        void Notice(string text)
        {
            mapNotice=text;
            noticeUntil=Time.realtimeSinceStartup+1.8f;
        }
        void BeginComparison(FitController actor)
        {
            if(!LiveOnMap(actor)) { Notice(UI.T("未选中大地图角色，请打开面板选择","Select a character in the panel","パネルでキャラクターを選択してください"));return; }
            if(actor.Paused) { Notice(actor.Title+UI.T("  ·  已手动暂停，保持原设置","  ·  Already paused","  ·  手動で一時停止中"));return; }
            comparing=actor;
            try { actor.Compare(true); Notice(actor.Title+UI.T("  ·  校正前    松开恢复","  ·  Before  /  Release to restore","  ·  補正前　キーを離すと戻ります")); }
            catch(System.Exception e) { Warn(e);EndComparison(); }
        }
        void EndComparison()
        {
            var actor=comparing;
            comparing=null;
            mapNotice=null;
            if(!actor || !actor.Comparing) return;
            try
            {
                actor.Compare(false);
                if(LiveOnMap(actor)) Notice(actor.Title+UI.T("  ·  已恢复自动校正","  ·  AutoFit resumed","  ·  補正を再開しました"));
            }
            catch(System.Exception e) { Warn(e); }
        }
        void OnApplicationFocus(bool focused) { if(!focused) EndComparison(); }
        void OnDisable() { EndComparison(); }

        void UpdateShortcuts(bool keyDown)
        {
            if(!keyDown && ReferenceEquals(comparing,null)) return;
            bool map=InMap();
            var panel=map?mapPanel.Value:hotkey.Value;
            var compare=mapCompare.Value;
            bool canCompare=map && CanUseMapKey(compare) && !compare.Equals(panel);
            if(!ReferenceEquals(comparing,null) && (!canCompare || !LiveOnMap(comparing) ||
                !comparing.Comparing || !compare.IsPressed())) EndComparison();
            if(!keyDown) return;
            if((!map || CanUseMapKey(panel)) && panel.IsDown())
            {
                visible=!visible;
                if(visible && map)
                {
                    mapSelection=PickActor(Camera.main);
                    if(mapSelection) selected=Characters.IndexOf(mapSelection);
                }
            }
            else if(canCompare && !comparing && compare.IsDown())
            {
                BeginComparison(visible ? (mapSelection ? mapSelection :
                    (selected>=0 && selected<Characters.Count ? Characters[selected] : null)) : PickActor(Camera.main));
            }
        }
        void DrawComparisonNotice()
        {
            if(mapNotice==null) return;
            if((!comparing && Time.realtimeSinceStartup>noticeUntil) || !InMap()) { mapNotice=null;return; }
            int depth=GUI.depth;
            GUI.depth=-1001;
            float width=Mathf.Min(410,Screen.width-12);
            GUI.Box(new Rect((Screen.width-width)*.5f,12,width,30),mapNotice);
            GUI.depth=depth;
        }
        static string KeyLabel(KeyCode key)
        {
            switch(key)
            {
                case KeyCode.LeftControl: return UI.T("左 Ctrl","Left Ctrl","左 Ctrl");
                case KeyCode.RightControl: return UI.T("右 Ctrl","Right Ctrl","右 Ctrl");
                case KeyCode.LeftShift: return UI.T("左 Shift","Left Shift","左 Shift");
                case KeyCode.RightShift: return UI.T("右 Shift","Right Shift","右 Shift");
                case KeyCode.LeftAlt: return UI.T("左 Alt","Left Alt","左 Alt");
                case KeyCode.RightAlt: return UI.T("右 Alt","Right Alt","右 Alt");
                case KeyCode.Backslash: return "\\";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                default: return key.ToString();
            }
        }
        static string KeyLabel(KeyboardShortcut key,bool map)
        {
            if(key.MainKey==KeyCode.None) return UI.T("未绑定","Unbound","未設定");
            if(map && !CanUseMapKey(key)) return UI.T("已禁用（与跳过键冲突）","Disabled (skip key)","無効（スキップキーと重複）");
            string label="";
            foreach(var mod in key.Modifiers) label+=KeyLabel(mod)+" + ";
            return label+KeyLabel(key.MainKey);
        }
    }
}
