using ChaCustom;
using UnityEngine;

namespace KKAutoFit
{
    // The normal KK edit viewport extends past the right screen edge.
    // Render one full-size color buffer while keeping the original screen
    // coordinates of the model. Leave capture cameras and custom lenses alone.
    internal static class MakerViewport
    {
        internal static bool External;
        static Camera changed;
        static Rect original;
        static Matrix4x4 installed;
        static int last=-10;
        internal static string Status
        {
            get
            {
                if(External) return "检测到独立相机修复插件，已交由它处理";
                if(!FitPlugin.View.Value) return "防残影已关闭";
                return Time.frameCount-last<=1?"编辑视图 · 全尺寸渲染，保持角色位置":"等待编辑器常规视图";
            }
        }
        internal static void Release()
        {
            End();
        }
        internal static void End()
        {
            var cam=changed;changed=null;
            if(!cam) return;
            if(cam.rect==new Rect(0,0,1,1)) cam.rect=original;
            if(cam.projectionMatrix==installed) cam.ResetProjectionMatrix();
        }
        internal static void Begin()
        {
            End();
            if(!FitPlugin.Running || !FitPlugin.View.Value || External || !GameContext.Maker) return;
            var maker=Singleton<CustomBase>.Instance;
            var ui=maker?maker.customCtrl:null;
            if(!ui || ui.saveMode || ui.hideFrontUI || !ui.customCap) return;
            var cam=ui.customCap.camMain;
            if(!cam || !cam.isActiveAndEnabled || cam.orthographic || cam.targetTexture ||
               cam.clearFlags!=CameraClearFlags.Depth || Screen.width<2 || Screen.height<2) return;
            Rect rect=cam.rect;
            if(Mathf.Abs(rect.x-.325f)>.0001f || rect.y!=0 || rect.width!=1 || rect.height!=1) return;
            Rect pixels=cam.pixelRect;
            float w=pixels.width/Screen.width;
            if(w<.65f || w>.70f || Mathf.Abs(pixels.height-Screen.height)>1) return;
            var m=cam.projectionMatrix;
            var expected=Matrix4x4.Perspective(cam.fieldOfView,cam.aspect,cam.nearClipPlane,cam.farClipPlane);
            for(int i=0;i<16;i++) if(Mathf.Abs(m[i]-expected[i])>.0001f) return;
            // Convert the original clip coordinates to the full frame.
            m.m00*=w;
            m.m02=1-2*pixels.x/Screen.width-w;
            original=rect;changed=cam;
            cam.rect=new Rect(0,0,1,1);
            installed=m;cam.projectionMatrix=m;
            last=Time.frameCount;
        }
    }
}
