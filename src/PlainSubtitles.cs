using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace GameLens
{
    static class PlainSubtitles
    {
        internal sealed class Block {
            public Rectangle Box;
            public string Text;
            public int Size;
        }
        // Combine tightly stacked source rows so the first translation cannot cover the next original.
        internal static List<Block> Layout(List<Line> lines,Rectangle region,Rectangle screen,int size){
            var groups=new List<Block>();
            foreach(var line in lines.OrderBy(l=>l.Box.Top).ThenBy(l=>l.Box.Left)){
                var r=line.Box;r.Offset(region.Location);
                var match=groups.LastOrDefault(b=>r.Top>=b.Box.Bottom-3 &&
                    r.Top-b.Box.Bottom<=Math.Max(r.Height,size*2) &&
                    Math.Min(r.Right,b.Box.Right)-Math.Max(r.Left,b.Box.Left)>Math.Min(b.Box.Width,r.Width)*.25);
                if(match==null)groups.Add(new Block{Box=r,Text=line.Chinese});
                else{match.Box=Rectangle.Union(match.Box,r);match.Text+="\n"+line.Chinese;}
            }
            var result=new List<Block>();
            var sources=groups.Select(b=>b.Box).ToArray();
            using(var tmp=new Bitmap(1,1))
            using(var g=Graphics.FromImage(tmp)){
                int width=Math.Max(1,screen.Width-12);
                foreach(var b in groups.OrderByDescending(o=>o.Box.Bottom)){
                    var src=b.Box;
                    for(int fs=size;fs>=10;fs-=2){
                        Size extent;
                        using(var f=Palette.Font(fs,true))extent=Size.Ceiling(g.MeasureString(b.Text,f,width));
                        int w=Math.Min(width,extent.Width+6),h=extent.Height+4;
                        int x=Math.Max(screen.Left+4,Math.Min(screen.Right-w-4,src.Left+(src.Width-w)/2));
                        var box=new Rectangle(x,src.Bottom+3,w,h);
                        // Prefer shrinking below the subtitle to moving above it.
                        if(box.Bottom>screen.Bottom && fs>11)continue;
                        if(box.Bottom>screen.Bottom && fs<=11){
                            using(var normal=Palette.Font(size,true)){
                                Size above=Size.Ceiling(g.MeasureString(b.Text,normal,width));
                                int aw=Math.Min(width,above.Width+6),ah=above.Height+4;
                                int ax=Math.Max(screen.Left+4,Math.Min(screen.Right-aw-4,src.Left+(src.Width-aw)/2));
                                box=new Rectangle(ax,src.Top-ah-3,aw,ah);
                                if(screen.Contains(box)&&!sources.Any(r=>r.IntersectsWith(box))&&!result.Any(r=>r.Box.IntersectsWith(box))){
                                    b.Box=box;b.Size=size;result.Add(b);break;
                                }
                                continue;
                            }
                        }
                        if(!screen.Contains(box)||sources.Any(r=>r.IntersectsWith(box))||
                            result.Any(r=>r.Box.IntersectsWith(box)))continue;
                        b.Box=box;b.Size=fs;result.Add(b);break;
                    }
                }
            }
            return result;
        }
        internal static void Draw(Graphics g,List<Block> blocks){
            using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            using(var shadow=new SolidBrush(Color.FromArgb(180,0,0,0))){
                foreach(var b in blocks)using(var f=Palette.Font(b.Size,true)){
                    var r=b.Box;r.Offset(1,1);g.DrawString(b.Text,f,shadow,r,fmt);
                    g.DrawString(b.Text,f,Brushes.White,b.Box,fmt);
                }
            }
        }
    }
}
