using System;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.IO;

namespace GameLens
{
    internal static class Program
    {
        [STAThread]
        static void Main(){
            bool first;
            using(var singleton=new Mutex(true,@"Local\GameLens_Desktop_1",out first)){
                if(!first){MessageBox.Show("映译已经在运行，请从任务栏打开。","映译");return;}
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try{Application.Run(new MainWindow());}
                catch(Exception ex){MessageBox.Show("无法启动。请将压缩包完整解压后运行。\n"+ex.GetBaseException().Message,"映译");}
            }
        }
    }

    sealed partial class MainWindow : Form {
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=55};
        readonly Translator translator=new Translator();
        readonly List<int> keys=new List<int>();
        readonly List<RegionState> zones=new List<RegionState>();
        readonly List<Target> exclusions=new List<Target>();
        Ocr ocr;
        Target target;
        WindowCapture capture;
        bool captureAttempted,active,single,busy,picking,closed;
        int cursor;
        DateTime due,captureLastFrame;
        CancellationTokenSource work;
        Example example;
        string keyError="";
        sealed class RegionState:IDisposable {
            public readonly Target Target;
            public readonly Overlay Layer=new Overlay();
            public bool Menu,Done;
            public long? Previous;
            public void ClearLive(){
                Layer.ClearTranslation();Previous=null;
            }
            public Rectangle DisplayArea;
            public RegionState(Target t,bool menu){Target=t;Menu=menu;}
            public void Dispose(){Layer.Dispose();}
        }
        public MainWindow(){
            BuildPanel();
            timer.Tick+=delegate{Tick();};timer.Start();
        }
        protected override void OnShown(EventArgs e){
            base.OnShown(e);
            var letters=new[]{Keys.R,Keys.S,Keys.T,Keys.M,Keys.L,Keys.A};
            for(int i=0;i<letters.Length;i++){
                if(Win.RegisterHotKey(Handle,i+1,0x4003,(uint)letters[i]))keys.Add(i+1);
                else keyError+=" "+letters[i];
            }
            if(keyError!="")warning="热键被占用：Ctrl + Alt +"+keyError;Invalidate();
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312 && !picking && !closed){
                switch(m.WParam.ToInt32()){
                    case 1:Pick(false);break;case 2:Toggle();break;case 3:Once();break;
                    case 4:SetMenu(!menu);break;case 5:LoadProfile();break;
                    case 6:if(Win.GetForegroundWindow()==Handle)ChooseGame();else AutoStart(Win.GetForegroundWindow());break;
                }return;
            }base.WndProc(ref m);
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            closed=true;timer.Stop();timer.Dispose();
            foreach(int id in keys)Win.UnregisterHotKey(Handle,id);
            Cancel();DisposeZones();StopCapture();
            if(!busy && ocr!=null)ocr.Dispose();
            if(example!=null)example.Close();SavePrefs();base.OnFormClosing(e);
        }
        void Cancel(){if(work!=null)work.Cancel();due=DateTime.MinValue;}
        void StopCapture(){if(capture!=null){capture.Dispose();capture=null;}captureAttempted=false;}
        void DisposeZones(){automatic=false;foreach(var z in zones)z.Dispose();zones.Clear();exclusions.Clear();target=null;}
        void ResetResults(){
            Cancel();foreach(var z in zones){z.Layer.ClearTranslation();z.Previous=null;z.Done=false;}
        }
        void SetMenu(bool value){
            menu=value;foreach(var z in zones)z.Menu=value;SettingsChanged();
            if(example!=null)example.ChangeMode(value);
        }
        void SettingsChanged(){ResetResults();warning="";recent=automatic?"自动识别整个游戏窗口内的文字。":"独立识别每个选区，可切换译文位置。";SavePrefs();RefreshKeys();}
        void Pause(){
            active=false;Cancel();StopCapture();foreach(var z in zones)z.Layer.Hide();
            info="已暂停，未读取或发送新文字。";if(example!=null){example.Result=info;example.Invalidate();}RefreshKeys();
        }
        void Start(bool justOnce){
            if(target==null||!target.Alive){Pick(justOnce);return;}
            Cancel();single=justOnce;active=true;warning="";
            foreach(var z in zones){z.Done=justOnce&&z.Layer.HasTranslation;z.Previous=null;}
            info=justOnce?"等待并固定各区域译文。":"正在识别指定游戏窗口。";RefreshKeys();
            if(Win.GetForegroundWindow()==Handle){WindowState=FormWindowState.Minimized;Win.SetForegroundWindow(target.Hwnd);}
        }
        void Toggle(){if(active)Pause();else if(target==null)ChooseGame();else Start(false);}
        void Once(){
            if(target==null||!target.Alive){Pick(true);return;}
            Start(!(active&&single));info=single?"固定当前译文；再次按 T 恢复实时。":"已恢复实时更新。";RefreshKeys();
        }
        void RestorePanel(){if(closed)return;WindowState=FormWindowState.Normal;Show();Activate();RefreshKeys();}
        void SetRegions(IntPtr hwnd,List<PickRegion> regions){
            var translated=regions.Where(r=>!r.Ignore).ToList();
            if(translated.Count<1||translated.Count>12)throw new InvalidOperationException("请选择 1–12 个翻译区域。");
            var client=Win.Client(hwnd);
            if(regions.Any(r=>!client.Contains(r.Box)))throw new InvalidOperationException("所有区域必须位于同一个游戏的客户区内。");
            for(int i=0;i<translated.Count;i++)for(int j=i+1;j<translated.Count;j++)
                if(translated[i].Box.IntersectsWith(translated[j].Box))throw new InvalidOperationException("翻译区域不能重叠。忽略区域可以覆盖图标。");
            var chosen=translated.Select(r=>new Target(hwnd,r.Box)).ToList();
            var ignored=regions.Where(r=>r.Ignore).Select(r=>new Target(hwnd,r.Box)).ToList();
            Cancel();StopCapture();DisposeZones();
            for(int i=0;i<chosen.Count;i++)zones.Add(new RegionState(chosen[i],translated[i].Menu));
            exclusions.AddRange(ignored);target=chosen[0];cursor=0;
            foreach(var z in zones){z.Layer.Backdrop=backdrop;z.Layer.BackgroundAlpha=opacity;z.Layer.ProtectedAreas=()=>exclusions.Select(e=>e.Area).ToList();}
        }
        async void Pick(bool justOnce){
            if(picking||closed)return;picking=true;
            bool old=active;active=false;Cancel();StopCapture();
            foreach(var z in zones)z.Layer.Hide();
            bool fromPanel=Win.GetForegroundWindow()==Handle;
            IntPtr oldHwnd=target!=null&&target.Alive?target.Hwnd:IntPtr.Zero;
            try{
                if(fromPanel)WindowState=FormWindowState.Minimized;
                await Task.Delay(220);if(closed)return;
                var fg=Win.GetForegroundWindow();
                var existing=new List<PickRegion>();
                if(!automatic && oldHwnd!=IntPtr.Zero && fg==oldHwnd){
                    existing.AddRange(zones.Select(z=>new PickRegion(z.Target.Area,z.Menu,false)));
                    existing.AddRange(exclusions.Select(z=>new PickRegion(z.Area,false,true)));
                }
                List<PickRegion> areas;
                using(var picker=new Picker(menu,existing)){
                    if(picker.ShowDialog()!=DialogResult.OK){active=old;if(fromPanel)RestorePanel();return;}
                    areas=picker.Regions.ToList();
                }
                var h=Win.Root(Win.Center(areas.First(r=>!r.Ignore).Box));
                if(h==IntPtr.Zero||h==Handle||h==Win.GetShellWindow())throw new InvalidOperationException("请框选游戏窗口内的文字。");
                if(example!=null && example.Handle!=h)example.Close();
                SetRegions(h,areas);try{if(example==null)RegionProfiles.Save(h,areas);}catch(Exception ex){warning="配置未保存："+ex.Message;}
                Start(justOnce);Win.SetForegroundWindow(h);
            }catch(Exception ex){active=old;info="框选未完成";warning=ex.Message;RestorePanel();}
            finally{picking=false;if(!closed)RefreshKeys();}
        }
        void LoadProfile(){
            if(picking||closed)return;
            try{
                IntPtr h=Win.GetForegroundWindow();
                if(h==Handle && target!=null)h=target.Hwnd;
                if(h==Handle || h==IntPtr.Zero)throw new InvalidOperationException("请在游戏前台按 Ctrl + Alt + L。");
                var areas=RegionProfiles.Load(h);
                if(areas.Count==0)throw new InvalidOperationException("此游戏尚未保存选区。");
                SetRegions(h,areas);Start(false);
            }catch(Exception ex){warning=ex.Message;RestorePanel();}
        }
        void Demo(){
            if(example!=null){example.Activate();Start(false);return;}
            Pause();example=new Example(menu,language);
            example.FrameChanged+=delegate{
                if(example==null)return;
                if(target==null||target.Hwnd!=example.Handle){
                    SetRegions(example.Handle,new List<PickRegion>{new PickRegion(example.ScreenArea,menu,false)});Start(false);
                }else if(single){example.Result="译文已固定，T 恢复实时。";}
                else{Cancel();foreach(var z in zones)z.Previous=null;}
            };
            example.FormClosed+=delegate{
                example=null;if(!closed){Pause();DisposeZones();info="示例已结束。";RestorePanel();}
            };
            WindowState=FormWindowState.Minimized;example.Show();example.Activate();example.ShowPage();
        }
        void Tick(){
            if(!active||picking||closed||target==null)return;
            if(!target.Alive){Pause();DisposeZones();info="目标窗口已关闭。";RestorePanel();return;}
            foreach(var z in zones){
                var a=z.Target.Area;
                if(!z.Target.Ready(a)){if(z.Layer.Visible)z.Layer.Hide();z.DisplayArea=Rectangle.Empty;}
                else if(z.DisplayArea!=a || (!z.Layer.Visible&&z.Layer.HasTranslation)){
                    z.Layer.RestoreTranslation(a);z.DisplayArea=a;
                }
            }
            if(automatic && Win.GetForegroundWindow()!=target.Hwnd){
                if(work!=null)Cancel();
                if(!single && zones[0].Layer.HasTranslation){zones[0].Layer.ClearTranslation();zones[0].Previous=null;}
                return;
            }
            if(busy||DateTime.UtcNow<due||Win.IsIconic(target.Hwnd))return;
            var znext=Enumerable.Range(0,zones.Count).Select(i=>zones[(cursor+i)%zones.Count])
                .FirstOrDefault(z=>z.Target.Capturable && (!single||!z.Done));
            if(znext==null)return;
            cursor=(zones.IndexOf(znext)+1)%zones.Count;Scan(znext);
        }
        async void Scan(RegionState z){
            var cts=new CancellationTokenSource();var ct=cts.Token;work=cts;busy=true;
            var hwnd=z.Target.Hwnd;var area=z.Target.Area;var local=z.Target.Local;
            bool mode=z.Menu,allow=online,auto=automatic;var lang=language;var position=mode?Placement.Cover:placement;
            var watch=System.Diagnostics.Stopwatch.StartNew();string backend="";
            try{
                Bitmap image=null;
                if(example!=null&&example.Handle==hwnd&&area==example.ScreenArea){image=example.Sample();backend="内置示例";}
                else{
                    if(!captureAttempted){
                        captureAttempted=true;
                        try{capture=new WindowCapture(hwnd);captureLastFrame=DateTime.UtcNow;}catch(Exception ex){warning="WGC 不可用："+ex.GetBaseException().Message;}
                    }
                    if(capture!=null)try{
                        using(var frame=capture.Read()){
                            if(frame!=null && new Rectangle(Point.Empty,frame.Size).Contains(local)){
                                if(!Win.HasContent(frame) && Ocr.Content(frame).IsEmpty){
                                    if(!single)z.ClearLive();
                                }else{
                                    captureLastFrame=DateTime.UtcNow;
                                image=frame.Clone(local,System.Drawing.Imaging.PixelFormat.Format32bppRgb);backend="窗口捕获";
                                }
                            }
                        }
                    }catch(Exception ex){capture.Dispose();capture=null;warning="窗口捕获不可用："+ex.GetBaseException().Message;}
                    if(image==null){
                        if(capture!=null && DateTime.UtcNow-captureLastFrame<TimeSpan.FromSeconds(2)){due=DateTime.UtcNow.AddMilliseconds(auto?75:180);return;}
                        using(var frame=await Task.Run(()=>Win.PrintClient(hwnd),ct)){
                            ct.ThrowIfCancellationRequested();
                            if(frame!=null&&new Rectangle(Point.Empty,frame.Size).Contains(local)){
                                image=frame.Clone(local,System.Drawing.Imaging.PixelFormat.Format32bppRgb);backend="窗口兼容捕获";
                            }
                        }
                        if(!auto && image==null && z.Target.Ready(area)){
                            image=z.Layer.CaptureSource(area,hwnd);backend="前台兼容截图";
                        }
                    }
                }
                if(image==null){if(!single)z.ClearLive();info=auto?"未获取窗口画面，请切换窗口化或手动框选。":"等待游戏画面。";due=DateTime.UtcNow.AddMilliseconds(500);return;}
                using(image){
                    ct.ThrowIfCancellationRequested();
                    if(!z.Target.Alive||z.Target.Area!=area)return;
                    var blocked=exclusions.Select(e=>Rectangle.Intersect(e.Area,area)).Where(r=>r.Width>0&&r.Height>0).ToList();
                    for(int i=0;i<blocked.Count;i++){var r=blocked[i];r.Offset(-area.X,-area.Y);blocked[i]=r;}
                    // Ignore boxes are masked before detection and any touching OCR
                    // line is then discarded instead of covering protected symbols.
                    using(var g=Graphics.FromImage(image))foreach(var r in blocked)g.FillRectangle(Brushes.Black,r);
                    long hash=Win.Fingerprint(image);
                    if(z.Previous==hash){if(single&&z.Layer.HasTranslation)z.Done=true;return;}
                    var raw=await Task.Run(delegate{
                        if(ocr==null)ocr=new Ocr();
                        return ocr.Read(image,lang==Language.English,ct,auto&&!mode,auto).Where(l=>!blocked.Any(r=>r.IntersectsWith(l.Box))).ToList();
                    },ct);
                    ct.ThrowIfCancellationRequested();
                    if(!z.Target.Alive||z.Target.Area!=area)return;
                    if(auto){
                        if(Win.GetForegroundWindow()!=hwnd)return;
                        raw=AutoRegions.Select(raw,image.Size,mode);
                    }
                    if(raw.Count==0){
                        if(!single)z.ClearLive();
                        info="等待游戏文字";recent="未检测到可翻译的文字。";
                        z.Previous=hash;return;
                    }
                    var output=translator.Translate(raw,lang,mode,false,ct,auto);
                    if(allow && output.Any(l=>String.IsNullOrWhiteSpace(l.Chinese))){
                        // Show local hits while waiting for the missing rows. Avoid stale subtitles.
                        if(!single){
                            z.Previous=null;
                            z.Layer.Backdrop=backdrop;z.Layer.BackgroundAlpha=opacity;
                            z.Layer.AcceptLines(area,output,mode || (auto && position==Placement.Cover),fontSize,position,z.Target.Ready(area),true);
                        }
                        var network=System.Diagnostics.Stopwatch.StartNew();
                        try{output=await Task.Run(()=>translator.Translate(raw,lang,mode,true,ct,auto),ct);}
                        catch(TranslationException ex){
                            if(!ct.IsCancellationRequested){
                                warning=ex.Message;info="联网失败，稍后重试。";due=DateTime.UtcNow.AddSeconds(1);
                            }
                            return;
                        }
                        // A slow response may describe a previous scene. Recheck the frame
                        // and use the populated memo on the next pass before displaying it.
                        if(!single && network.ElapsedMilliseconds>500 && !ct.IsCancellationRequested){
                            z.Previous=null;return;
                        }
                    }
                    ct.ThrowIfCancellationRequested();
                    if(!z.Target.Alive||z.Target.Area!=area)return;
                    var show=output.Where(l=>!String.IsNullOrWhiteSpace(l.Chinese)).ToList();
                    if(auto && Win.GetForegroundWindow()!=hwnd)return;
                    if(show.Count==0){
                        if(!single)z.ClearLive();
                        info="暂无匹配译文";recent="已检测到文字，请检查词表或联网设置。";
                        z.Previous=hash;return;
                    }
                    z.Layer.Backdrop=backdrop;z.Layer.BackgroundAlpha=opacity;
                    z.Layer.AcceptLines(area,show,mode || (auto && position==Placement.Cover),fontSize,position,z.Target.Ready(area),true);
                    z.Previous=hash;z.Done=single;
                    info=backend+" · "+(auto?"自动 "+show.Count+" 处":zones.Count+" 区域")+" · "+watch.ElapsedMilliseconds+" ms";
                    recent=String.Join(" / ",show.Select(l=>l.Chinese));warning="";
                    if(example!=null){example.Result=info;example.Invalidate();}
                }
            }catch(OperationCanceledException){}
            catch(Exception ex){if(!ct.IsCancellationRequested&&!closed){if(!single)z.ClearLive();warning=ex.GetBaseException().Message;info="更新失败，等待重试。";due=DateTime.UtcNow.AddSeconds(2);}}
            finally{busy=false;work=null;cts.Dispose();if(!closed){if(due<DateTime.UtcNow)due=DateTime.UtcNow.AddMilliseconds(auto?65:120);Invalidate();}else if(ocr!=null)ocr.Dispose();}
        }
    }
}
