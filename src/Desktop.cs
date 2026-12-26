using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;

namespace GameLens
{
    static class Win
    {
        [DllImport("user32")] internal static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32")] internal static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32")] internal static extern IntPtr GetAncestor(IntPtr hwnd,uint type);
        [DllImport("user32")] internal static extern IntPtr GetShellWindow();
        [DllImport("user32")] internal static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32")] static extern bool GetClientRect(IntPtr hwnd,out NativeRect rect);
        [DllImport("user32")] static extern bool ClientToScreen(IntPtr hwnd,ref Point pt);
        [DllImport("user32")] internal static extern bool SetWindowDisplayAffinity(IntPtr h,uint flags);
        [DllImport("user32")] internal static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32")] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dc,ref Point pos,ref Size size,
            IntPtr src,ref Point origin,uint color,ref Blend blend,uint flags);
        [DllImport("user32")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
        [DllImport("gdi32")] static extern bool BitBlt(IntPtr dest,int x,int y,int w,int h,IntPtr source,int sx,int sy,uint operation);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {public byte Op,Flags,Opacity,Format;}
        public static IntPtr Root(Point at){return GetAncestor(WindowFromPoint(at),2);}
        public static Point Center(Rectangle box){return new Point(box.Left+box.Width/2,box.Top+box.Height/2);}
        public static Rectangle Client(IntPtr hwnd){
            Point pt=Point.Empty;NativeRect r;
            if(!GetClientRect(hwnd,out r) || !ClientToScreen(hwnd,ref pt))return Rectangle.Empty;
            return new Rectangle(pt.X,pt.Y,r.Right,r.Bottom);
        }
        [DllImport("user32")] static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
        [DllImport("user32")] static extern bool IsHungAppWindow(IntPtr hwnd);
        public static Bitmap PrintClient(IntPtr hwnd){
            var area=Client(hwnd);
            if(IsHungAppWindow(hwnd) || area.Width<1 || area.Height<1 || (long)area.Width*area.Height>16000000)return null;
            var img=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb);
            bool ok=false;
            try{
                using(var g=Graphics.FromImage(img)){
                    g.Clear(Color.Black);
                    var dc=g.GetHdc();try{ok=PrintWindow(hwnd,dc,3);}finally{g.ReleaseHdc(dc);}
                }
                if(ok && HasContent(img))return img;
            }catch{img.Dispose();throw;}
            img.Dispose();return null;
        }
        public static bool HasContent(Bitmap image){
            Color first=image.GetPixel(0,0);
            for(int y=0;y<image.Height;y+=Math.Max(1,image.Height/17))
                for(int x=0;x<image.Width;x+=Math.Max(1,image.Width/17))
                    if(image.GetPixel(x,y).ToArgb()!=first.ToArgb())return true;
            return false;
        }
        public static Bitmap Capture(Rectangle r){
            var bitmap=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppRgb);
            try{
                using(var g=Graphics.FromImage(bitmap)) g.CopyFromScreen(r.Location,Point.Empty,r.Size,CopyPixelOperation.SourceCopy);
                return bitmap;
            }catch{bitmap.Dispose();throw;}
        }
        // Read the same visible client rectangle without moving the overlay.
        public static Bitmap CaptureClient(IntPtr hwnd,Rectangle area){
            Rectangle client=Client(hwnd);
            if(!client.Contains(area))return null;
            IntPtr source=GetDC(hwnd);
            if(source==IntPtr.Zero)return null;
            Bitmap image=null;
            try{
                image=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb);
                using(var g=Graphics.FromImage(image)){
                    IntPtr dest=g.GetHdc();
                    try{
                        if(!BitBlt(dest,0,0,area.Width,area.Height,source,area.X-client.X,area.Y-client.Y,0x00CC0020))return null;
                    }finally{g.ReleaseHdc(dest);}
                }
                var result=image;image=null;return result;
            }finally{ReleaseDC(hwnd,source);if(image!=null)image.Dispose();}
        }
        public static unsafe long Fingerprint(Bitmap b){
            var bits=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try{
                long key=17;
                unchecked{
                    for(int y=0;y<b.Height;y+=3){
                        int* p=(int*)((byte*)bits.Scan0+y*bits.Stride);
                        for(int x=y%5;x<b.Width;x+=4)key=(key*1000003)^(p[x]&0x00ffffff);
                    }
                }
                return key;
            }finally{b.UnlockBits(bits);}
        }
        public static void PaintLayer(IntPtr hwnd,Bitmap image,Point pos){
            var dc=GetDC(IntPtr.Zero);var src=CreateCompatibleDC(dc);
            var bmp=image.GetHbitmap(Color.FromArgb(0));var saved=SelectObject(src,bmp);
            try{
                Point zero=Point.Empty;var size=image.Size;
                var blend=new Blend{Opacity=255,Format=1};
                if(!UpdateLayeredWindow(hwnd,dc,ref pos,ref size,src,ref zero,0,ref blend,2))
                    throw new InvalidOperationException("无法绘制译文，请切换到无边框或窗口模式。");
            }finally{
                SelectObject(src,saved); DeleteObject(bmp);DeleteDC(src);ReleaseDC(IntPtr.Zero,dc);
            }
        }
    }

    sealed class Target
    {
        public readonly IntPtr Hwnd;
        readonly uint pid;
        readonly Rectangle client, local;
        public Target(IntPtr hwnd,Rectangle selected)
        {
            Hwnd=hwnd;
            Win.GetWindowThreadProcessId(hwnd,out pid);
            client=Win.Client(hwnd);
            local=Rectangle.Intersect(selected,client);
            if(local.Width<20 || local.Height<12 || local.Width*local.Height<0.72*selected.Width*selected.Height)
                throw new InvalidOperationException("请在同一个游戏窗口内框选文字。");
            local.Offset(-client.X,-client.Y);
        }
        public bool Alive{get{uint id;Win.GetWindowThreadProcessId(Hwnd,out id);return Win.IsWindow(Hwnd)&&id==pid;}}
        public Rectangle Area{
            get{
                var r=Win.Client(Hwnd);
                double sx=(double)r.Width/client.Width,sy=(double)r.Height/client.Height;
                return new Rectangle(r.X+(int)Math.Round(local.Left*sx),r.Y+(int)Math.Round(local.Top*sy),
                                     (int)Math.Round(local.Width*sx),(int)Math.Round(local.Height*sy));
            }
        }
        public bool Capturable {get{return Alive && !Win.IsIconic(Hwnd) && Area.Width>=20 && Area.Height>=12;}}
        public Rectangle Local {get{var a=Area;var c=Win.Client(Hwnd);a.Offset(-c.X,-c.Y);return a;}}
        public bool Ready(Rectangle box)
        {
            if(Win.GetForegroundWindow()!=Hwnd || !Alive || Win.IsIconic(Hwnd) || box!=Area ||
               box.Width<20 || box.Height<12 || !Screen.FromRectangle(box).Bounds.Contains(box))return false;
            // Skip captures when another window obscures a sampled point in the selection.
            for(int y=0;y<3;y++)for(int x=0;x<3;x++)
                if(Win.Root(new Point(box.Left+3+x*(box.Width-7)/2,box.Top+3+y*(box.Height-7)/2))!=Hwnd)return false;
            return true;
        }
    }

    sealed class PickRegion {
        public Rectangle Box;
        public bool Menu,Ignore;
        public PickRegion(Rectangle box,bool menu,bool ignore){Box=box;Menu=menu;Ignore=ignore;}
    }
    sealed class Picker : Form {
        Point anchor;
        bool dragging, nextMenu,ignore;
        int selected=-1;
        Rectangle drag;
        public readonly List<PickRegion> Regions=new List<PickRegion>();
        public Rectangle Selection {get{return Regions.Count>0?Regions[0].Box:Rectangle.Empty;}}
        public Picker():this(true,null){}
        public Picker(bool menu,IEnumerable<PickRegion> existing){
            nextMenu=menu;
            if(existing!=null)Regions.AddRange(existing.Select(r=>new PickRegion(r.Box,r.Menu,r.Ignore)));
            Text="映译 · 多区域框选";FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            Bounds=SystemInformation.VirtualScreen;TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;
            BackColor=Color.FromArgb(10,15,22);Opacity=.38;Cursor=Cursors.Cross;KeyPreview=true;
        }
        protected override void OnShown(EventArgs e){base.OnShown(e);Bounds=SystemInformation.VirtualScreen;Activate();}
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Escape){DialogResult=DialogResult.Cancel;return;}
            if(e.KeyCode==Keys.Enter && Regions.Any(r=>!r.Ignore)){DialogResult=DialogResult.OK;return;}
            if(e.KeyCode==Keys.M){nextMenu=!nextMenu;if(selected>=0&&!Regions[selected].Ignore)Regions[selected].Menu=nextMenu;}
            if(e.KeyCode==Keys.I){ignore=!ignore;selected=-1;}
            if(e.KeyCode==Keys.Delete||e.KeyCode==Keys.Back){
                if(selected<0)selected=Regions.Count-1;
                if(selected>=0){Regions.RemoveAt(selected);selected=-1;}
            }
            if(selected>=0 && (e.KeyCode==Keys.Left||e.KeyCode==Keys.Right||e.KeyCode==Keys.Up||e.KeyCode==Keys.Down)){
                int step=e.Control?10:1;int dx=e.KeyCode==Keys.Left?-step:e.KeyCode==Keys.Right?step:0;
                int dy=e.KeyCode==Keys.Up?-step:e.KeyCode==Keys.Down?step:0;
                var r=Regions[selected].Box;
                if(e.Shift){r.Width=Math.Max(20,r.Width+dx);r.Height=Math.Max(12,r.Height+dy);}
                else r.Offset(dx,dy);
                if(SystemInformation.VirtualScreen.Contains(r))Regions[selected].Box=r;
            }
            Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Right){
                var pt=PointToScreen(e.Location);int i=Regions.FindLastIndex(r=>r.Box.Contains(pt));
                if(i>=0)Regions.RemoveAt(i);selected=-1;Invalidate();return;
            }
            if(e.Button!=MouseButtons.Left)return;anchor=e.Location;dragging=true;Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(!dragging)return;
            drag=Rectangle.FromLTRB(Math.Min(e.X,anchor.X),Math.Min(e.Y,anchor.Y),Math.Max(e.X,anchor.X),Math.Max(e.Y,anchor.Y));Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(!dragging)return;OnMouseMove(e);dragging=false;Capture=false;
            if(drag.Width>=20 && drag.Height>=12 && Regions.Count<24){
                Regions.Add(new PickRegion(RectangleToScreen(drag),nextMenu,ignore));selected=Regions.Count-1;
            }else selected=Regions.FindLastIndex(r=>r.Box.Contains(PointToScreen(e.Location)));
            drag=Rectangle.Empty;Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            using(var f=new Font("Microsoft YaHei UI",22,FontStyle.Bold,GraphicsUnit.Pixel)){
                foreach(var screen in Screen.AllScreens){
                    var r=RectangleToClient(screen.Bounds);
                    g.DrawString("连续拖框  · Enter 完成  · Esc 取消  · M 菜单/剧情  · I 忽略图标  · 右键删除",f,Brushes.White,r.Left+24,r.Top+24);
                    g.DrawString("当前："+(ignore?"忽略区":nextMenu?"菜单 / 独立文字":"剧情 / 相邻对白")+"    点击选择，方向键移动，Shift+方向键调整尺寸",f,Brushes.Aquamarine,r.Left+24,r.Top+60);
                }
                for(int i=0;i<Regions.Count;i++){
                    var item=Regions[i];var r=RectangleToClient(item.Box);var color=item.Ignore?Color.OrangeRed:item.Menu?Color.Aquamarine:Color.DeepSkyBlue;
                    using(var pen=new Pen(color,i==selected?5:2))g.DrawRectangle(pen,r);
                    using(var brush=new SolidBrush(color))g.DrawString((i+1)+" "+(item.Ignore?"忽略":item.Menu?"菜单":"剧情"),f,brush,r.Left,r.Top-f.Height);
                }
                if(dragging)using(var pen=new Pen(Color.White,3))g.DrawRectangle(pen,drag);
            }
        }
    }

    sealed class Overlay : Form
    {
        public bool Excluded {get;private set;}
        public Color Backdrop=Color.FromArgb(13,22,34);
        public int BackgroundAlpha=255;
        public Func<List<Rectangle>> ProtectedAreas;
        readonly LayerProbe probe=new LayerProbe();
        readonly HeldTranslation held=new HeldTranslation();
        public bool HasTranslation {get{return held.HasText;}}
        public void ClearTranslation(){
            held.Clear();probe.Clear();Hide();
        }
        public void RestoreTranslation(Rectangle area){
            if(held.HasText)DrawTranslation(area);
        }

        public Bitmap CaptureSource(Rectangle area,IntPtr hwnd){
            var image=Win.Capture(area);
            if(!Visible || !probe.Matches(image))return image;
            // If a compositor includes our overlay, try the game client DC. Never
            // hide the layer between frames and never send our own text to OCR.
            image.Dispose();
            var behind=Win.CaptureClient(hwnd,area);
            if(behind==null || !probe.Matches(behind))return behind;
            behind.Dispose();return null;
        }
        public Overlay(){
            Text="映译  ·  译文";
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual; TopMost=true;
            Bounds=new Rectangle(0,0,1,1);
            Excluded=Environment.OSVersion.Version.Build>=19041 && Win.SetWindowDisplayAffinity(Handle,0x11);
        }
        protected override void OnShown(EventArgs e){
            base.OnShown(e);
            if(!Excluded && Environment.OSVersion.Version.Build>=19041)
                Excluded=Win.SetWindowDisplayAffinity(Handle,0x11);
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams{
            get{
                var p=base.CreateParams;
                p.ExStyle|=0x80000|0x20|0x80|0x08000000; // layered, transparent, tool, no activate
                return p;
            }
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
            base.WndProc(ref m);
        }
        static Graphics SetUp(Bitmap b){
            var g=Graphics.FromImage(b);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            return g;
        }
        void Render(Bitmap b,Point where){
            if(!Visible){Bounds=new Rectangle(where,b.Size);Show();}
            Win.PaintLayer(Handle,b,where);
        }
        public void Caption(Rectangle region,string text,int size,bool top)
        {
            var screen=Screen.FromRectangle(region).Bounds;
            int maxWidth=Math.Min(screen.Width-30,Math.Max(region.Width,(int)(screen.Width*.58)));
            int maxHeight=Math.Max(90,screen.Height/3);
            using(var font=new Font("Microsoft YaHei UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter}){
                SizeF extent;
                using(var dummy=new Bitmap(1,1))using(var g=SetUp(dummy))extent=g.MeasureString(text,font,maxWidth-36,fmt);
                int w=Math.Min(maxWidth,(int)Math.Ceiling(extent.Width)+38),h=Math.Min(maxHeight,(int)Math.Ceiling(extent.Height)+19);
                int x=Math.Max(screen.Left+6,Math.Min(screen.Right-6-w,region.Left+(region.Width-w)/2));
                int y=top?region.Top-h-8:region.Bottom+8;
                if(y+h>screen.Bottom-5)y=region.Top-h-8;
                if(y<screen.Top+5)y=region.Bottom+8;
                if(y+h>screen.Bottom-5)y=screen.Bottom-h-12;

                using(var image=new Bitmap(w,h,PixelFormat.Format32bppPArgb)){
                    using(var g=SetUp(image)){
                        PaintUtil.Fill(g,new Rectangle(0,0,w-1,h-1),11,Color.FromArgb(BackgroundAlpha,Backdrop));
                        g.DrawString(text,font,Brushes.White,new RectangleF(12,3,w-24,h-6),fmt);
                    }
                    var offset=new Point(x-region.Left,y-region.Top);
                    probe.Set(image,offset,Rectangle.Intersect(new Rectangle(offset,image.Size),new Rectangle(Point.Empty,region.Size)));
                    Render(image,new Point(x,y));
                }
            }
        }
        public void ShowLines(Rectangle region,List<Line> lines,bool menu,int size,Placement position){
            AcceptLines(region,lines,menu,size,position,true);
        }
        public void AcceptLines(Rectangle region,List<Line> lines,bool menu,int size,Placement position,bool display,bool exact=false){
            bool changed=held.Update(region.Size,lines,menu,size,position,exact);
            if(!held.HasText){probe.Clear();Hide();return;}
            if(display && (changed || !Visible))DrawTranslation(region);
        }
        public void Notice(Rectangle area,string message,int size,bool top){
            if(!HasTranslation)Caption(area,message,size,top);
        }
        void DrawTranslation(Rectangle region){
            var visible=held.At(region.Size);
            if(!held.Menu && held.Position==Placement.Plain){
                var screen=Screen.FromRectangle(region).Bounds;
                var blocks=PlainSubtitles.Layout(visible,region,screen,held.FontSize);
                if(blocks.Count==0){Hide();return;}
                Rectangle bounds=blocks.Select(b=>b.Box).Aggregate(Rectangle.Union);
                using(var bmp=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppPArgb)){
                    using(var g=SetUp(bmp)){
                        g.TranslateTransform(-bounds.X,-bounds.Y);
                        if(ProtectedAreas!=null)foreach(var r in ProtectedAreas())g.ExcludeClip(r);
                        PlainSubtitles.Draw(g,blocks);
                    }
                    probe.Clear();Render(bmp,bounds.Location);
                }
                return;
            }
            if(!held.Menu && held.Position!=Placement.Cover){
                Caption(region,String.Join("\n",visible.Select(l=>l.Chinese)),held.FontSize,held.Position==Placement.Above);
                return;
            }
            using(var image=new Bitmap(region.Width,region.Height,PixelFormat.Format32bppPArgb)){
                using(var g=SetUp(image)){
                    CoverRenderer.Draw(g,region.Size,visible,held.Menu,held.FontSize,Backdrop,BackgroundAlpha);
                    if(ProtectedAreas!=null){
                        g.CompositingMode=CompositingMode.SourceCopy;g.SmoothingMode=SmoothingMode.None;
                        foreach(var area in ProtectedAreas()){var r=Rectangle.Intersect(region,area);if(r.Width>0&&r.Height>0){r.Offset(-region.X,-region.Y);g.FillRectangle(Brushes.Transparent,r);}}
                    }
                }
                probe.Set(image,Point.Empty,visible[0].Box);
                Render(image,region.Location);
            }
        }
    }

    static class PaintUtil
    {
        public static void Fill(Graphics g,Rectangle r,int radius,Color color){
            int d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
            using(var b=new SolidBrush(color))using(var p=new GraphicsPath()){
                if(d<2){g.FillRectangle(b,r);return;}
                p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
                p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
                p.CloseFigure();g.FillPath(b,p);
            }
        }
    }
}
