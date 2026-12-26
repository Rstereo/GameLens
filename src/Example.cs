using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace GameLens
{
    // A local, reproducible trial without having to install or launch a game.
    sealed class Example:Form
    {
        public event Action FrameChanged;
        public string Note="",Result="";
        bool menu;
        int page;
        readonly Language lang;
        readonly Rectangle region=new Rectangle(45,116,670,210);
        public Rectangle ScreenArea {get{return RectangleToScreen(region);}}
        public Example(bool mode,Language language){
            lang=language;menu=mode;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Text="映译  ·  试译示例";
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;DoubleBuffered=true;KeyPreview=true;
            ClientSize=new Size(760,465);StartPosition=FormStartPosition.CenterScreen;
            BackColor=Palette.Base;Cursor=Cursors.Hand;
            MouseClick+=delegate{page++;ShowPage();};
            KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)Close();else if(e.KeyCode==Keys.Space){page++;ShowPage();}};
        }
        public void ShowPage(){Result="正在识别…";Invalidate();if(FrameChanged!=null)FrameChanged();}
        public void ChangeMode(bool mode){menu=mode;ShowPage();}
        public Bitmap Sample(){
            var b=new Bitmap(region.Width,region.Height);
            bool jp=lang==Language.Japanese || (lang==Language.Auto && page%2==1);
            using(var g=Graphics.FromImage(b))
            using(var bg=new LinearGradientBrush(new Rectangle(Point.Empty,b.Size),Color.FromArgb(36,53,73),Color.FromArgb(20,30,46),26f))
            using(var f=new Font(jp?"Yu Gothic UI":"Segoe UI",27,FontStyle.Regular,GraphicsUnit.Pixel)){
                g.FillRectangle(bg,0,0,b.Width,b.Height);
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                if(menu){
                    var items=jp?new[]{"はじめから","続きから","設定","ゲーム終了"}:new[]{"New Game","Load Game","Settings","Exit Game"};
                    PaintUtil.Fill(g,new Rectangle(27,13+(page%4)*48,616,41),8,Color.FromArgb(36,97,97));
                    for(int i=0;i<items.Length;i++)g.DrawString(items[i],f,Brushes.White,48,14+i*48);
                }else{
                    if(page%6==5)return b;
                    string text=page%6==4?(jp?"おやすみ！":"Thank you!") : jp?(page%4==1?"村の外に出ると危険です。":"一緒に森を探しに行きましょう。"):
                        (page%4==0?"Find the key to the castle gate.":"We must leave before the sun rises.");
                    using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                        g.DrawString(text,f,Brushes.White,new Rectangle(10,12,b.Width-20,b.Height-24),fmt);
                }
            }
            return b;
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            var g=e.Graphics;
            Palette.Text(g,menu?"菜单试译   /   逐行覆盖":"剧情试译   /   合并对白",new Rectangle(45,8,670,40),17,Palette.Mint,true);
            using(var b=Sample())g.DrawImageUnscaled(b,region.Location);
            Palette.Text(g,!menu&&page%6==5?"空白帧 · 实时模式下译文应消失":Result,new Rectangle(10,392,740,21),14,Palette.Mint,false,true);
            Palette.Text(g,"点击换一页      Ctrl + Alt + M  切换模式      Esc  返回",new Rectangle(5,413,750,33),15,Palette.Muted,false,true);
        }
    }
}


