using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;

namespace GameLens
{
    // Exact live scans replace all rows. No timers or screen
    // captures are retained. Coordinates stay relative to the selected region.
    sealed class HeldTranslation
    {
        List<Line> lines=new List<Line>();
        Size initial;
        public int FontSize {get;private set;}
        public bool Menu {get;private set;}
        public Placement Position {get;private set;}
        public bool HasText{get{return lines.Count!=0;}}
        public void Clear(){lines.Clear();}
        public List<Line> At(Size size){
            if(!HasText || initial==size)return lines;
            double sx=(double)size.Width/initial.Width,sy=(double)size.Height/initial.Height;
            return lines.Select(l=>new Line(Rectangle.FromLTRB((int)(l.Box.Left*sx),(int)(l.Box.Top*sy),
                           (int)Math.Ceiling(l.Box.Right*sx),(int)Math.Ceiling(l.Box.Bottom*sy)),l.Text)
                           {Chinese=l.Chinese}).ToList();
        }
        static bool Same(Line a,Line b){
            var x=a.Box;var y=b.Box;
            return a.Chinese==b.Chinese && Math.Abs(x.Top-y.Top)<=3 && Math.Abs(x.Left-y.Left)<=3 &&
                Math.Abs(x.Bottom-y.Bottom)<=3 && Math.Abs(x.Right-y.Right)<=3;
        }
        public bool Update(Size size,List<Line> incoming,bool menu,int fontSize,Placement position,bool exact=false){
            var valid=incoming.Where(l=>!String.IsNullOrWhiteSpace(l.Chinese)).ToList();
            if(valid.Count==0){
                if(!exact || !HasText)return false;
                Clear();return true;
            }
            if(HasText && menu==Menu && fontSize==FontSize && position==Position){
                var old=At(size);
                // A partial reading of the same menu must not erase other rows.
                if((!exact || valid.Count==old.Count) && valid.Count<=old.Count && valid.All(l=>old.Any(o=>Same(o,l))))return false;
            }
            lines=valid.Select(l=>new Line(l.Box,l.Text){Chinese=l.Chinese}).ToList();
            initial=size;Menu=menu;FontSize=fontSize;Position=position;
            return true;
        }
    }

    // Compare a few pixels from our own rendered layer, never from a previous
    // game screenshot. This detects systems that include layered windows in GDI.
    sealed class LayerProbe
    {
        readonly List<Point> points=new List<Point>();
        readonly List<Color> colors=new List<Color>();
        public void Clear(){points.Clear();colors.Clear();}
        public void Set(Bitmap layer,Point offset,Rectangle box){
            Clear();
            if(box.Width<4 || box.Height<4)return;
            for(int row=1;row<=5;row++)for(int col=1;col<=7;col++){
                var p=new Point(box.Left+box.Width*col/8,box.Top+box.Height*row/6);
                int x=p.X-offset.X,y=p.Y-offset.Y;
                if(x<0 || x>=layer.Width || y<0 || y>=layer.Height)continue;
                var color=layer.GetPixel(x,y);
                if(color.A<210)continue;
                points.Add(p);colors.Add(color);
            }
        }
        public bool Matches(Bitmap image){
            if(points.Count<12)return false;
            int misses=0;
            for(int i=0;i<points.Count;i++){
                var p=points[i];
                if(p.X<0 || p.X>=image.Width || p.Y<0 || p.Y>=image.Height)return false;
                Color a=colors[i],b=image.GetPixel(p.X,p.Y);
                if(Math.Abs(a.R-b.R)>3 || Math.Abs(a.G-b.G)>3 || Math.Abs(a.B-b.B)>3)
                    if(++misses>points.Count/8)return false;
            }
            return true;
        }
    }
}
