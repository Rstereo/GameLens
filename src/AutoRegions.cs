using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace GameLens {
    static class AutoRegions {
        // Work in original client pixels. Prioritize dialogue near the bottom
        // for dense HUDs, then restore reading order for translation.
        internal static List<Line> Select(List<Line> raw,Size size,bool menu){
            var bounds=new Rectangle(Point.Empty,size);
            var valid=raw.Where(l=>bounds.Contains(l.Box) && l.Box.Height>=Math.Max(9,size.Height/105)
                && l.Box.Width>=10 && TextFilter.Accept(l.Text)
                && l.Text.Length<=300 && !l.Text.Contains("://") && !l.Text.Contains("@"));
            var chosen=valid.OrderByDescending(l=>!menu && l.Box.Top>size.Height*.55)
                .ThenByDescending(l=>l.Box.Height).ThenBy(l=>l.Box.Top);
            var output=new List<Line>();int chars=0;
            foreach(var l in chosen){
                if(chars+l.Text.Length>1200)continue;
                if(output.Any(o=>o.Box.IntersectsWith(l.Box) && o.Text==l.Text))continue;
                output.Add(l);chars+=l.Text.Length;
                if(output.Count==16)break;
            }
            return output.OrderBy(l=>l.Box.Top).ThenBy(l=>l.Box.Left).ToList();
        }
    }

    sealed partial class MainWindow {
        bool automatic;
        delegate bool EnumCallback(IntPtr hwnd,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumCallback callback,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,System.Text.StringBuilder text,int max);
        bool Eligible(IntPtr h){
            if(h==IntPtr.Zero || h==Handle || h==Win.GetShellWindow() || !IsWindowVisible(h) || Win.IsIconic(h))return false;
            uint pid,shell,own;
            Win.GetWindowThreadProcessId(h,out pid);
            Win.GetWindowThreadProcessId(Handle,out own);
            Win.GetWindowThreadProcessId(Win.GetShellWindow(),out shell);
            var r=Win.Client(h);
            return pid!=0 && pid!=own && pid!=shell && r.Width>=160 && r.Height>=90;
        }
        void ChooseGame(){
            if(picking || closed)return;
            picking=true;Cancel();
            try{
                using(var dialog=new Form{Text="自动识别 · 选择游戏窗口",StartPosition=FormStartPosition.CenterParent,
                    ClientSize=new Size(480,320),FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,
                    BackColor=Palette.Base,ForeColor=Palette.Ink}){
                    var list=new ListBox{Bounds=new Rectangle(16,60,448,200),BackColor=Palette.Surface,ForeColor=Palette.Ink,HorizontalScrollbar=true};
                    var handles=new List<IntPtr>();
                    EnumWindows(delegate(IntPtr h,IntPtr data){
                        if(Eligible(h)){
                            var title=new System.Text.StringBuilder(512);
                            if(GetWindowText(h,title,title.Capacity)>0){handles.Add(h);list.Items.Add(title.ToString());}
                        }
                        return true;
                    },IntPtr.Zero);
                    var ok=new Button{Text="开始识别",Bounds=new Rectangle(342,272,122,32),BackColor=Palette.Dim,Enabled=false,DialogResult=DialogResult.OK};
                    list.SelectedIndexChanged+=delegate{ok.Enabled=list.SelectedIndex>=0;};
                    list.DoubleClick+=delegate{if(ok.Enabled)ok.PerformClick();};
                    dialog.Controls.Add(new Label{Bounds=new Rectangle(16,12,448,46),Text="请选择已打开且未最小化的游戏。仅在游戏位于前台时扫描整个客户区。\n"+
                        (online?"联网时，识别出的未命中文字会发往第三方翻译服务。":"离线模式只使用词表和缓存。")});
                    dialog.Controls.Add(list);dialog.Controls.Add(ok);dialog.AcceptButton=ok;
                    if(dialog.ShowDialog(this)==DialogResult.OK && list.SelectedIndex>=0)AutoStart(handles[list.SelectedIndex]);
                }
            }finally{picking=false;}
        }
        void AutoStart(IntPtr h){
            try{
                if(!Eligible(h))throw new InvalidOperationException("请切到游戏窗口，按 Ctrl + Alt + A。");
                if(example!=null)example.Close();
                SetRegions(h,new List<PickRegion>{new PickRegion(Win.Client(h),menu,false)});
                automatic=true;
                Start(false);
                info="自动定位游戏文字中，切回游戏后继续扫描。";
                recent="Ctrl + Alt + S 暂停，Ctrl + Alt + R 手动框选。";
                WindowState=FormWindowState.Minimized;
                Win.SetForegroundWindow(h);
            }catch(Exception ex){warning=ex.Message;RestorePanel();}
        }
    }
}
