using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.Linq;

namespace GameLens
{
    internal enum Placement { Cover, Above, Below, Plain }

    internal static class CoverRenderer
    {
        static readonly Color Background=Color.FromArgb(13,22,34);

        // Bounds are relative to the captured region, not the monitor. Keep menu
        // labels in their own columns even when their translations are longer.
        static Rectangle Slot(Rectangle source,Size size,List<Line> lines,bool menu){
            int left=0,right=size.Width,top=0,bottom=size.Height;
            if(menu)foreach(var line in lines){
                var other=line.Box;
                if(other.Top<source.Bottom && other.Bottom>source.Top){
                    if(other.Left>=source.Right)right=Math.Min(right,(source.Right+other.Left)/2);
                    if(other.Right<=source.Left)left=Math.Max(left,(source.Left+other.Right)/2);
                }
                if(other.Left<source.Right && other.Right>source.Left){
                    if(other.Top>=source.Bottom)bottom=Math.Min(bottom,(source.Bottom+other.Top)/2-1);
                    if(other.Bottom<=source.Top)top=Math.Max(top,(other.Bottom+source.Top)/2+1);
                }
            }
            if(menu){
                top=Math.Max(top,source.Top-3);
                bottom=Math.Min(bottom,source.Bottom+3);
            }
            return Rectangle.FromLTRB(left,top,right,bottom);
        }

        static Rectangle Centered(Rectangle box,Rectangle limit,int width,int height){
            int x=Math.Max(limit.Left,Math.Min(limit.Right-width,box.Left+(box.Width-width)/2));
            int y=Math.Max(limit.Top,Math.Min(limit.Bottom-height,box.Top+(box.Height-height)/2));
            return new Rectangle(x,y,width,height);
        }

        static void DrawBlock(Graphics g,Rectangle box,Rectangle limit,string text,int size,bool menu,Color background){
            if(box.Width<1 || box.Height<1 || limit.Width<1 || limit.Height<1)return;
            int padX=Math.Min(4,Math.Max(1,box.Height/10)),padY=Math.Min(2,Math.Max(1,box.Height/12));
            limit=Rectangle.Intersect(limit,Rectangle.Inflate(box,padX+Math.Max(4,box.Width/12),padY+2));
            if(limit.Width<1||limit.Height<1)return;
            int allowedWidth=Math.Max(1,limit.Width-2*padX);
            int maxHeight=limit.Height;
            int start=Math.Min(size,Math.Max(10,(int)(box.Height*.82)));

            using(var fmt=new StringFormat()){
                fmt.Alignment=StringAlignment.Center;
                fmt.LineAlignment=StringAlignment.Center;
                fmt.Trimming=StringTrimming.EllipsisCharacter;
                if(menu)fmt.FormatFlags|=StringFormatFlags.NoWrap;
                for(int fs=start;fs>=9;fs--){
                    using(var font=Palette.Font(fs,true)){
                        var natural=g.MeasureString(text,font);
                        int targetWidth=Math.Max(box.Width,(int)Math.Ceiling(natural.Width)+2);
                        // A long paragraph can wrap near its original width rather
                        // than stretching all the way across the selection.
                        if(!menu && box.Height>fs*2 && fs>12)
                            targetWidth=Math.Min(targetWidth,Math.Max(box.Width,fs*9));
                        int inner=Math.Min(allowedWidth,targetWidth);
                        var measured=menu?natural:g.MeasureString(text,font,inner,fmt);
                        int neededHeight=(int)Math.Ceiling(measured.Height)+2*padY;
                        if(fs>9 && (neededHeight>maxHeight || (menu && natural.Width>inner)))continue;
                        int width=inner+2*padX;
                        int height=Math.Min(maxHeight,Math.Max(box.Height,neededHeight));
                        var panel=Centered(box,limit,width,height);
                        Rectangle cover=Rectangle.Union(panel,box);
                        if(menu)cover=Rectangle.Intersect(cover,limit);
                        var composite=g.CompositingMode;var smoothing=g.SmoothingMode;g.SmoothingMode=SmoothingMode.None;g.CompositingMode=CompositingMode.SourceCopy;
                        using(var fill=new SolidBrush(background))g.FillRectangle(fill,cover);
                        g.CompositingMode=composite;g.SmoothingMode=smoothing;
                        var textBox=new RectangleF(panel.Left+padX,panel.Top,inner,height);
                        g.DrawString(text,font,Brushes.White,textBox,fmt);
                        return;
                    }
                }
            }
        }
        public static void Draw(Graphics g,Size size,List<Line> lines,bool menu,int sizePx){
            Draw(g,size,lines,menu,sizePx,Background,255);
        }
        public static void Draw(Graphics g,Size size,List<Line> lines,bool menu,int sizePx,Color background,int alpha){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            var region=new Rectangle(Point.Empty,size);
            foreach(var item in lines){
                if(String.IsNullOrWhiteSpace(item.Chinese))continue;
                var box=Rectangle.Intersect(item.Box,region);
                if(box.Width<=0 || box.Height<=0)continue;
                DrawBlock(g,box,Slot(box,size,lines,menu),item.Chinese,sizePx,menu,Color.FromArgb(alpha,background));
            }
        }
    }
}
