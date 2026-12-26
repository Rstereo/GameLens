using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.IO;

namespace GameLens
{
    static class Palette
    {
        public static readonly Color Base=Color.FromArgb(15,21,31), Surface=Color.FromArgb(25,34,48),
            Button=Color.FromArgb(37,49,67), Ink=Color.FromArgb(238,244,252),
            Muted=Color.FromArgb(161,179,201), Mint=Color.FromArgb(105,231,200),
            Dim=Color.FromArgb(29,70,69), Gold=Color.FromArgb(255,202,128);
        public static Font Font(float px,bool bold=false){
            return new Font("Microsoft YaHei UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        public static void Text(Graphics g, string text,Rectangle rect,float size,Color color,bool bold=false,bool center=false){
            using(var f=Font(size,bold))
                TextRenderer.DrawText(g,text,f,rect,color,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|
                  TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
                  (center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
        }
    }
    sealed class ActionKey : Button
    {
        public int Style;
        bool hover;
        public ActionKey(){
            Cursor=Cursors.Hand;
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            Color bg=Style==2?Palette.Mint:Style==1?Palette.Dim:Palette.Button;
            Color fg=Style==2?Palette.Base:Style==1?Palette.Mint:Palette.Ink;
            if(!Enabled){bg=Palette.Surface;fg=Palette.Muted;}
            else if(hover)bg=ControlPaint.Light(bg,.12f);
            PaintUtil.Fill(g,new Rectangle(0,0,Width-1,Height-1),Math.Max(6,Height/5),bg);
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,fg,TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPrefix|
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,Width-10,Height-10),fg,bg);
        }
    }
    sealed partial class MainWindow : Form
    {
        readonly string prefs=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                          "GameLens","options.txt");
        float z;
        int P(int a){return (int)Math.Round(a*z);}
        Rectangle R(int x,int y,int w,int h){return new Rectangle(P(x),P(y),P(w),P(h));}
        readonly List<ActionKey> sections=new List<ActionKey>();
        ActionKey select,run,once,onlineButton,cover,above,below,plain,smaller,bigger;
        string info="游戏内按 Ctrl + Alt + A 自动识别，或点击自动识别选择窗口。";
        string recent="自动扫描整个游戏窗口。按 Ctrl + Alt + R 可手动框选。";
        string warning="";
        bool menu,online=true;
        Placement placement=Placement.Cover;
        Placement CurrentPlacement { get { return menu?Placement.Cover:placement; } }
        Language language;
        int fontSize=28;
        Color backdrop=Color.FromArgb(13,22,34);
        int opacity=166;

        internal static int ReadOpacity(int alpha,bool migrated){
            return !migrated && alpha==255 ? 166 : Math.Max(64,Math.Min(255,alpha));
        }
        void ReadPrefs(){
            try{
                var a=File.ReadAllText(prefs).Split(',');
                if(a.Length<5)return;
                int lang=int.Parse(a[0]),size=int.Parse(a[1]);
                if(lang<0 || lang>2 || size<14 || size>64)return;
                language=(Language)lang;fontSize=size;menu=a[2]=="1";// The legacy fourth field was a binary above/below preference.
                // Migrate either old value to the requested in-place default.
                placement=a[3]=="plain"?Placement.Plain:a[3]=="above"?Placement.Above:a[3]=="below"?Placement.Below:Placement.Cover;
                online=a[4]=="1";
                if(a.Length>=7){int color,alpha;if(int.TryParse(a[5],out color))backdrop=Color.FromArgb(color); if(int.TryParse(a[6],out alpha))opacity=ReadOpacity(alpha,a.Length>=8);}
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(OverflowException){}
        }
        void SavePrefs(){
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(prefs));
                File.WriteAllText(prefs,String.Join(",",(int)language,fontSize,menu?1:0,placement.ToString().ToLowerInvariant(),online?1:0,backdrop.ToArgb(),opacity,"v16"));
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        ActionKey Key(string label,int x,int y,int w,int h,Action action,int style=0,bool panel=true){
            var key=new ActionKey{Text=label,Style=style,Bounds=R(x,y,w,h),BackColor=panel?Palette.Surface:Palette.Base,
                Font=Palette.Font((h>=44?15:14)*z,h>=44)};
            key.Click+=(s,e)=>action();
            Controls.Add(key);
            return key;
        }
        void BuildPanel(){
            ReadPrefs();
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Text="映译 1.6  ·  游戏屏幕翻译";BackColor=Palette.Base;
            DoubleBuffered=true;MaximizeBox=false; FormBorderStyle=FormBorderStyle.FixedSingle;
            StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.None;
            var screen=Screen.PrimaryScreen.WorkingArea;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))z=Math.Max(.78f,Math.Min(Math.Min((screen.Height-90)/565f,(screen.Width-28)/606f),g.DpiX/96f));
            ClientSize=new Size(P(606),P(565));
            StartPosition=FormStartPosition.Manual;
            Location=new Point(screen.Left+(screen.Width-Width)/2,screen.Top+(screen.Height-Height)/2);
            var modes=new[]{"剧情字幕","菜单原位","英日自动","英语","日语"};
            for(int i=0;i<modes.Length;i++){
                int id=i;
                int x=i<2?146+202*i:146+(i-2)*135;
                var item=Key(modes[i],x,i<2?111:162,i<2?194:126,37,delegate{
                    if(id<=1)SetMenu(id==1);
                    else {language=(Language)(id-2);SettingsChanged();}
                });
                sections.Add(item);
            }
            smaller=Key("－",146,213,42,36,delegate{fontSize-=2;SettingsChanged();});
            bigger=Key("＋",257,213,42,36,delegate{fontSize+=2;SettingsChanged();});
            cover=Key("覆盖原文",307,213,72,36,delegate{placement=Placement.Cover;SettingsChanged();});
            above=Key("上方",384,213,44,36,delegate{placement=Placement.Above;SettingsChanged();});
            below=Key("下方",433,213,44,36,delegate{placement=Placement.Below;SettingsChanged();});
            plain=Key("下方纯字",482,213,78,36,delegate{placement=Placement.Plain;SettingsChanged();});
            onlineButton=Key("",146,264,396,36,delegate{online=!online;SettingsChanged();});
            Key("自动识别  Ctrl+Alt+A",26,332,178,48,ChooseGame,2,false);
            select=Key("手动框选",213,332,135,48,delegate{Pick(false);},0,false);
            run=Key("开始",360,332,105,48,Toggle,0,false);
            once=Key("固定译文",476,332,104,48,Once,0,false);
            Key("试译",460,403,101,31,Demo);
            Key("显示设置",337,403,114,31,Appearance);
            Key("读取配置",226,403,103,31,LoadProfile);

            RefreshKeys();
        }
        void Appearance(){
            using(var dialog=new Form{Text="译文显示设置",ClientSize=new Size(380,225),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
                Color chosen=backdrop;
                var alpha=new TrackBar{Minimum=25,Maximum=100,Value=(int)Math.Round(opacity/255.0*100),Bounds=new Rectangle(22,42,330,40),TickFrequency=25};
                var label=new Label{Text="背景不透明度 "+alpha.Value+"%",Bounds=new Rectangle(22,16,330,23)};
                alpha.ValueChanged+=delegate{label.Text="背景不透明度 "+alpha.Value+"%";};
                var color=new Button{Text="选择背景颜色",BackColor=chosen,ForeColor=Color.White,Bounds=new Rectangle(22,100,330,40)};
                color.Click+=delegate{using(var picker=new ColorDialog{Color=chosen,FullOpen=true})if(picker.ShowDialog(dialog)==DialogResult.OK){chosen=picker.Color;color.BackColor=chosen;color.ForeColor=chosen.GetBrightness()>.5?Color.Black:Color.White;}};
                var save=new Button{Text="确定",DialogResult=DialogResult.OK,Bounds=new Rectangle(180,167,80,35)};
                var cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(272,167,80,35)};
                dialog.Controls.AddRange(new Control[]{alpha,label,color,save,cancel});dialog.AcceptButton=save;dialog.CancelButton=cancel;
                if(dialog.ShowDialog(this)==DialogResult.OK){backdrop=chosen;opacity=(int)Math.Round(alpha.Value*255/100.0);foreach(var zone in zones){zone.Layer.Backdrop=backdrop;zone.Layer.BackgroundAlpha=opacity;if(zone.Layer.Visible)zone.Layer.RestoreTranslation(zone.Target.Area);}SavePrefs();}
            }
        }
        void RefreshKeys(){
            for(int i=0;i<sections.Count;i++){
                sections[i].Style=(i==(menu?1:0)||i==(int)language+2)?1:0;sections[i].Invalidate();
            }
            select.Text=target==null||automatic?"手动框选":"编辑选区";
            run.Text=active?(single?"隐藏":"暂停"):(target==null?"选窗口":"继续");
            run.Style=active?1:0;run.Invalidate();
            once.Text=active && single?"恢复实时":"固定译文";
            once.Style=active && single?1:0;once.Invalidate();
            smaller.Enabled=fontSize>14;bigger.Enabled=fontSize<64;
            above.Enabled=below.Enabled=plain.Enabled=!menu;
            plain.Style=CurrentPlacement==Placement.Plain?1:0;plain.Invalidate();
            cover.Style=CurrentPlacement==Placement.Cover?1:0;
            above.Style=CurrentPlacement==Placement.Above?1:0;
            below.Style=CurrentPlacement==Placement.Below?1:0;
            cover.Invalidate();above.Invalidate();below.Invalidate();
            onlineButton.Style=online?1:0;
            onlineButton.Text=online?"本地词表优先  +  联网翻译  ·  点击切至离线":"仅本地词表  ·  点击开启联网翻译";
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(z<=0)return;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            PaintUtil.Fill(g,R(27,22,48,48),P(14),Palette.Mint);
            PaintUtil.Fill(g,R(37,33,27,21),P(5),Palette.Base);
            using(var brush=new SolidBrush(Palette.Base))g.FillPolygon(brush,new[]{
                new Point(P(43),P(52)),new Point(P(43),P(60)),new Point(P(52),P(52))});
            using(var pen=new Pen(Palette.Mint,2*z)){
                g.DrawLine(pen,P(43),P(41),P(58),P(41));g.DrawLine(pen,P(43),P(47),P(53),P(47));
            }
            Palette.Text(g,"映译",R(89,16,88,37),24*z,Palette.Ink,true);
            Palette.Text(g,"游戏屏幕翻译    /    简体中文",R(90,51,310,20),13*z,Palette.Muted);
            PaintUtil.Fill(g,R(451,28,128,35),P(17),active?Palette.Dim:Palette.Surface);
            Palette.Text(g,active?(single?"●  固定显示":"●  实时翻译"):(target==null?"○  等待选择":"Ⅱ  已暂停"),
                R(451,28,128,35),14*z,active?Palette.Mint:Palette.Muted,true,true);
            PaintUtil.Fill(g,R(26,91,554,227),P(15),Palette.Surface);
            var labels=new[]{"显示模式","原文语言","字号与位置","翻译方式"};
            for(int i=0;i<4;i++)Palette.Text(g,labels[i],R(49,111+i*51,94,36),14*z,Palette.Muted,true);
            Palette.Text(g,fontSize+" px",R(189,213,67,36),14*z,Palette.Ink,true,true);
            PaintUtil.Fill(g,R(26,393,554,105),P(14),Palette.Surface);
            Palette.Text(g,automatic?"自动 · 全窗口":zones.Count>0?"已选 "+zones.Count+" 个区域":"等待选择",R(46,404,174,28),14*z,Palette.Mint,true);
            Palette.Text(g,info,R(46,438,513,24),14*z,Palette.Ink);
            Palette.Text(g,String.IsNullOrEmpty(warning)?recent:warning,R(46,464,513,22),13*z,
                String.IsNullOrEmpty(warning)?Palette.Muted:Palette.Gold);
            Palette.Text(g,"Ctrl + Alt     R  框选      S  暂停 / 继续      T  固定 / 解锁      L  读取配置",R(12,506,582,25),13*z,Palette.Ink,false,true);
            Palette.Text(g,online?"本机识别  ·  仅将未命中词表的文字发往慕名 API（QQ 翻译）":"本机识别  ·  离线时只显示词表与本次运行已缓存的译文",
                R(12,532,582,21),12*z,Palette.Muted,false,true);
        }
    }
}
