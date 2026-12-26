using System;
using System.Threading;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace GameLens
{
    static class Check
    {
        static void Verify(bool ok,string detail){
            if(!ok)throw new Exception("FAIL: "+detail);
            Console.WriteLine("PASS "+detail);
        }
        static Bitmap Sample(){
            var image=new Bitmap(900,270);
            using(var g=Graphics.FromImage(image))
            using(var en=new Font("Segoe UI",30,GraphicsUnit.Pixel))
            using(var ja=new Font("Yu Gothic UI",32,GraphicsUnit.Pixel)){
                g.Clear(Color.FromArgb(18,21,33));
                g.DrawString("Find the key to the castle gate.",en,Brushes.White,40,17);
                g.DrawString("村の外に出ると危険です。",ja,Brushes.White,40,77);
                g.DrawString("Load Game",en,Brushes.White,40,147);
                g.DrawString("Settings",en,Brushes.White,40,199);
            }
            return image;
        }
        static void TestAuto(Ocr engine){
            var ct=CancellationToken.None;
            var tr=new Translator();
            using(var frame=new Bitmap(1920,1080))
            using(var g=Graphics.FromImage(frame))
            using(var font=new Font("Segoe UI",42,GraphicsUnit.Pixel)){
                foreach(int x in new[]{120,1260}){
                    g.Clear(Color.FromArgb(18,21,33));
                    g.DrawString("Load Game",font,Brushes.White,x,760);
                    g.DrawString("Settings",font,Brushes.White,x,840);
                    g.Flush();
                    var found=AutoRegions.Select(engine.Read(frame,false,ct,false,true),frame.Size,true);
                    var translated=tr.Translate(found,Language.Auto,true,false,ct,true);
                    Verify(translated.Any(l=>l.Chinese=="读取存档" && Math.Abs(l.Box.Left-x)<40) &&
                        translated.Any(l=>l.Chinese=="设置"),"auto locate + translate at "+x);
                }
                using(var small=new Font("Segoe UI",32,GraphicsUnit.Pixel)){
                    g.Clear(Color.FromArgb(15,25,45));
                    string[] labels={"New Game","Load Game","Game Settings","Return to Main Menu","Leave the village","Stay in the village"};
                    for(int j=0;j<labels.Length;j++)g.DrawString(labels[j],small,Brushes.White,400,420+j*39);
                    g.Flush();
                    var input=AutoRegions.Select(engine.Read(frame,false,ct,true,true),frame.Size,false);
                    Verify(input.Select(x=>x.Text).SequenceEqual(labels),"recognize six dense options");
                    Verify(Enumerable.Range(1,5).All(i=>input[i].Box.Top>=input[i-1].Box.Bottom+2),"nonoverlapping dense option rectangles");
                    foreach(bool menu in new[]{true,false}){
                        var outputs=tr.Translate(input,Language.Auto,menu,false,ct,true);
                        Verify(outputs.Count==6,"six separate options, menu="+menu);
                    }
                    Verify(tr.Translate(input,Language.Auto,false,false,ct).Count==6,"manual choices not joined by length");
                    using(var layer=new Bitmap(1920,1080,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
                        foreach(var l in input)l.Chinese="独立选项";
                        using(var painter=Graphics.FromImage(layer))CoverRenderer.Draw(painter,layer.Size,input,true,28,Color.Black,166);
                        Verify(input.All(l=>layer.GetPixel(l.Box.Left+2,l.Box.Top+2).A==166),"65 percent backdrop");
                        Verify(Enumerable.Range(1,5).All(i=>layer.GetPixel(450,input[i].Box.Top-1).A==0),"transparent row separators");
                    }
                    Verify(MainWindow.ReadOpacity(255,false)==166 && MainWindow.ReadOpacity(255,true)==255 && MainWindow.ReadOpacity(120,false)==120,"migrate only legacy opaque setting");
                    using(var bg=new SolidBrush(Color.FromArgb(15,25,45)))g.FillRectangle(bg,380,420,500,39);
                    g.DrawString("End Game",small,Brushes.White,400,420);g.Flush();
                    var updated=engine.Read(frame,false,ct,true,true);
                    Verify(updated.Any(l=>l.Text=="End Game")&&!updated.Any(l=>l.Text=="New Game"),"changed text invalidates crop cache");
                }
                g.Clear(Color.Black);g.Flush();
                Verify(AutoRegions.Select(engine.Read(frame,false,ct,false,true),frame.Size,false).Count==0,"empty screen");
                var dense=Enumerable.Range(0,24).Select(i=>new Line(new Rectangle(10+i*60,40,55,40),"Item "+i)).ToList();
                dense.Add(new Line(new Rectangle(400,955,490,28),"Follow the river."));
                var kept=AutoRegions.Select(dense,frame.Size,false);
                Verify(kept.Count==16 && kept.Last().Text=="Follow the river.","dense HUD prioritizes subtitles");
                int requests=0;
                var mock=new Translator((s,j,c)=>{requests++;return "甲\n乙";});
                var batch=mock.Translate(dense.Take(2).ToList(),Language.Auto,true,true,ct,true);
                Verify(requests==1 && batch[0].Chinese=="甲" && batch[1].Chinese=="乙","automatic menu preserves row order in one mock request");
                var state=new HeldTranslation();
                var rows=new List<Line>{new Line(new Rectangle(30,20,120,32),"Settings"){Chinese="设置"},
                    new Line(new Rectangle(30,70,120,32),"Load Game"){Chinese="读取存档"}};
                state.Update(frame.Size,rows,true,28,Placement.Cover,true);
                rows.RemoveAt(1);
                Verify(state.Update(frame.Size,rows,true,28,Placement.Cover,true) && state.At(frame.Size).Count==1,"auto remove vanished row");
            }
        }
        static void Pump(){for(int i=0;i<12;i++){Application.DoEvents();Thread.Sleep(25);}}
        static string PreviewPath(string name){
            var dir=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"FyCheck"));
            return System.IO.Path.Combine(dir.FullName,name+".png");
        }
        static void TestCover(Bitmap source,List<Line> translated,bool menu,string preview){
            using(var layer=new Bitmap(source.Width,source.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
                using(var g=Graphics.FromImage(layer))CoverRenderer.Draw(g,source.Size,translated,menu,28);
                bool opaque=true,ink=true;
                foreach(var line in translated){
                    var r=line.Box;
                    int bright=0;
                    for(int y=r.Top;y<r.Bottom;y++)for(int x=r.Left;x<r.Right;x++){
                        var pixel=layer.GetPixel(x,y);
                        if(pixel.A!=255){if(opaque)Console.WriteLine("First transparent pixel "+x+","+y+" a="+pixel.A+" box="+r);opaque=false;}
                        if(pixel.R>180)bright++;
                    }
                    if(bright<12)ink=false;
                }
                if(!opaque || !ink)Console.WriteLine("Cover diagnosis "+preview+" opaque="+opaque+" ink="+ink);
                Verify(opaque && ink && layer.GetPixel(0,0).A==0,"opaque text coverage and transparent surroundings: "+preview);
                if(menu)Verify(layer.GetPixel(70,58).A==0,"space between menu rows stays transparent");
                if(savePreviews)using(var pair=new Bitmap(source.Width,source.Height*2)){
                    using(var g=Graphics.FromImage(pair)){
                        g.DrawImageUnscaled(source,0,0);g.DrawImageUnscaled(source,0,source.Height);
                        g.DrawImageUnscaled(layer,0,source.Height);
                    }
                    pair.Save(PreviewPath(preview),System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }
        static void TestLive(){
            var frame=new Size(900,540);var r=new Rectangle(100,195,650,200);
            var a=new Line(new Rectangle(120,10,240,32),"Thank you"){Chinese="谢谢"};
            var b=new Line(new Rectangle(110,52,260,32),"Good night"){Chinese="晚安"};
            var input=new List<Line>{a,b};
            var state=new HeldTranslation();
            state.Update(r.Size,input,false,26,Placement.Plain,true);
            Verify(state.Update(r.Size,new List<Line>{a},false,26,Placement.Plain,true)&&state.At(r.Size).Count==1,"manual live removes one vanished subtitle");
            Verify(state.Update(r.Size,new List<Line>(),false,26,Placement.Plain,true)&&!state.HasText,"empty live frame clears previous subtitle");
            state.Update(r.Size,input,false,26,Placement.Plain,true);
            Verify(state.Update(r.Size,new List<Line>{new Line(a.Box,"Unknown")},false,26,Placement.Plain,true)&&!state.HasText,"offline miss clears stale text");
            var screen=new Rectangle(Point.Empty,frame);
            var blocks=PlainSubtitles.Layout(input,r,screen,26);
            Verify(blocks.Count==1&&blocks[0].Box.Top==r.Top+b.Box.Bottom+3&&blocks[0].Box.Top<r.Bottom,"plain subtitles anchored under OCR block instead of selection");
            using(var bmp=new Bitmap(frame.Width,frame.Height)){
                using(var g=Graphics.FromImage(bmp))PlainSubtitles.Draw(g,blocks);
                int white=0,clear=0;var box=blocks[0].Box;
                for(int y=box.Top;y<box.Bottom;y++)for(int x=box.Left;x<box.Right;x++){
                    var c=bmp.GetPixel(x,y);if(c.A==0)clear++;if(c.R>200&&c.A>180)white++;
                }
                Verify(white>25&&clear>box.Width*box.Height/2&&bmp.GetPixel(box.Left,box.Top).A==0,"plain white text without panel or border");
            }
            var edge=PlainSubtitles.Layout(input,new Rectangle(100,455,650,85),screen,26);
            Verify(edge.Count==1&&screen.Contains(edge[0].Box)&&edge[0].Box.Bottom<=465,"screen edge fallback protects original");
            var local=new Translator((s,j,c)=>{throw new Exception("unexpected network request");});
            var keys=new[]{"「おやすみ！」","Hシーン回想","Affection Level","I’m sorry!","好 感 度","Skip adult scenes","「やめて！」","Scene replay"};
            var rows=local.Translate(keys.Select(t=>new Line(a.Box,t)).ToList(),Language.Auto,true,true,CancellationToken.None);
            Verify(rows.Select(o=>o.Chinese).SequenceEqual(new[]{"晚安","成人场景回放","好感度","对不起","好感度","跳过成人场景","停下","场景回放"}),"local EN/JA dialogue, adult menus and normalized punctuation");
            int calls=0;
            var test=new Translator((s,j,c)=>{calls++;return "甲\n乙";});
            var batch=test.Translate(new List<Line>{new Line(a.Box,"Test Alpha"),new Line(b.Box,"Test Beta")},Language.Auto,true,true,CancellationToken.None);
            Verify(calls==1&&batch[0].Chinese=="甲"&&batch[1].Chinese=="乙","manual menu batches requests without joining options");
        }
        static void TestRetention(){
            var state=new HeldTranslation();
            var size=new Size(530,200);
            var first=new Line(new Rectangle(20,20,100,30),"Load"){Chinese="读取存档"};
            var second=new Line(new Rectangle(20,75,100,30),"Save"){Chinese="保存游戏"};
            var old=new List<Line>{first,second};
            Verify(state.Update(size,old,true,24,Placement.Cover),"first valid overlay");
            for(int i=0;i<200;i++){
                if(state.Update(size,new List<Line>(),true,24,Placement.Cover))throw new Exception("empty scan cleared overlay");
            }
            Verify(state.HasText && state.At(size).Count==2,"non-live hold stays fixed through 200 empty updates");
            var partial=new List<Line>{new Line(new Rectangle(21,19,100,31),"Load"){Chinese="读取存档"}};
            Verify(!state.Update(size,partial,true,24,Placement.Cover) && state.At(size).Count==2,"partial OCR and small position jitter keep existing menu");
            Verify(!state.Update(size,new List<Line>{new Line(first.Box,"Missing")},true,24,Placement.Cover),"empty translation ignored");
            Verify(state.At(new Size(1060,400))[1].Box==new Rectangle(40,150,200,60),"hold follows window scale");
            Verify(state.Update(size,new List<Line>{new Line(first.Box,"Next"){Chinese="下一步"}},true,24,Placement.Cover)
                && state.At(size).Count==1 && state.At(size)[0].Chinese=="下一步","new translation replaces old output");
            state.Clear();
            Verify(!state.HasText,"explicit clear removes retained text");
            using(var layer=new Bitmap(size.Width,size.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            using(var scene=new Bitmap(size.Width,size.Height)){
                using(var g=Graphics.FromImage(scene))g.Clear(Color.Brown);
                using(var g=Graphics.FromImage(layer))CoverRenderer.Draw(g,size,old,true,24);
                var check=new LayerProbe();
                check.Set(layer,Point.Empty,first.Box);
                Verify(!check.Matches(scene),"unobstructed game content accepted");
                using(var g=Graphics.FromImage(scene))g.DrawImageUnscaled(layer,Point.Empty);
                Verify(check.Matches(scene),"self-captured translation rejected without hiding");
            }
        }
        static bool savePreviews;
        static void TestDesktop(Bitmap image,List<Line> lines){
            using(var window=new Form{ClientSize=image.Size,StartPosition=FormStartPosition.CenterScreen,
                FormBorderStyle=FormBorderStyle.FixedSingle,Text="GameLens | Local screen test",BackgroundImage=image})
            using(var overlay=new Overlay()){
                window.TopMost=true;window.Show();window.Activate();Win.SetForegroundWindow(window.Handle);Pump();
                var r=window.RectangleToScreen(window.ClientRectangle);
                var target=new Target(window.Handle,r);
                Console.WriteLine("ours="+window.Handle+" foreground="+Win.GetForegroundWindow()+" center="+Win.Root(Win.Center(r))+" client="+r+" area="+target.Area+" screen="+Screen.FromRectangle(r).Bounds);
                var focus=Win.GetForegroundWindow();
                if(focus==IntPtr.Zero){
                    Verify(!target.Ready(r),"no foreground means no capture");
                    Console.WriteLine("SKIP foreground activation on non-interactive desktop");
                }else Verify(target.Ready(r),"foreground match and coordinates");
                var smaller=new Rectangle(r.X+11,r.Y+21,r.Width-45,r.Height-34);
                Verify(new Target(window.Handle,smaller).Area==smaller,"relative coordinates");
                long before=0;
                if(focus!=IntPtr.Zero)
                using(var snap=Win.Capture(r))before=Win.Fingerprint(snap);
                Console.WriteLine("WDA_EXCLUDEFROMCAPTURE="+overlay.Excluded);
                overlay.ShowLines(r,lines,true,24,Placement.Cover);Pump();
                var placement=Win.Client(overlay.Handle);
                Verify(placement==r,"initial native overlay exactly matches selection");
                overlay.ShowLines(r,new List<Line>(),true,24,Placement.Cover);
                overlay.Notice(r,"network timeout",20,false);Pump();
                Verify(overlay.Visible && overlay.HasTranslation && Win.Client(overlay.Handle)==placement,"empty frame and failure notice preserve overlay");
                overlay.Hide();Pump();
                Verify(!overlay.Visible && overlay.HasTranslation,"hidden on focus loss, text retained");
                overlay.RestoreTranslation(r);Pump();
                Verify(overlay.Visible && Win.Client(overlay.Handle)==placement,"restored over the same text");
                Verify(Win.GetForegroundWindow()==focus,"overlay never takes focus");
                if(focus!=IntPtr.Zero) Verify(target.Ready(r),"game receives mouse events through overlay");
                Verify(Win.Root(new Point(r.X+95,r.Y+165))==window.Handle,"menu click-through");
                if(focus!=IntPtr.Zero)using(var snap=overlay.CaptureSource(r,window.Handle))Verify(snap==null || Win.Fingerprint(snap)==before,"overlay absent from OCR input");
                overlay.ShowLines(r,lines,false,24,Placement.Cover);Pump();
                Verify(overlay.Visible && Win.Root(new Point(r.X+95,r.Y+32))==window.Handle,"dialogue click-through");
                overlay.ShowLines(r,lines,false,24,Placement.Above);Pump();
                Verify(overlay.Visible && Win.GetForegroundWindow()==focus,"dialogue placement");
                overlay.ClearTranslation();
                Verify(!overlay.HasTranslation && !overlay.Visible,"clear on pause");
                window.Close();
                Verify(!target.Alive,"stop on window close");
            }
        }

        [STAThread]
        static int Main(string[] args){
            Console.OutputEncoding=System.Text.Encoding.UTF8;
            try{
                Application.EnableVisualStyles();
                savePreviews=args.Contains("ui");
                if(savePreviews){
                    using(var form=new MainWindow()){
                        form.Show();Pump();
                        using(var b=new Bitmap(form.Width,form.Height)){
                            form.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                            b.Save(PreviewPath("panel"));
                        }
                    }
                }
                TestRetention();TestLive();
                Verify(!TextFilter.Accept("HP 100") && !TextFilter.Accept("RT") && !TextFilter.Accept("★▲") && !TextFilter.Accept("123%") && TextFilter.Accept("New Game") && TextFilter.Accept("設定"),"icon and key filtering");
                if(args.Contains("capture")){
                    using(var win=new Form{ClientSize=new Size(420,250),Text="GameLens Window Capture Test",BackColor=Color.DarkBlue}){
                        win.Show();Pump();
                        try{using(var cap=new WindowCapture(win.Handle)){
                            Console.WriteLine("WGC initialized");
                            Bitmap got=null;for(int i=0;i<20 && got==null;i++){Pump();got=cap.Read();}
                            using(got){Verify(got!=null,"WGC received frame");Console.WriteLine("Frame "+got.Size);}
                        }}catch(Exception ex){Console.WriteLine("WGC diagnostic: "+ex);}
                        using(var frame=Win.PrintClient(win.Handle)){Console.WriteLine("PrintWindow: "+(frame==null?"unavailable":frame.Size.ToString()));}
                        win.Close();
                    }
                }
                var token=CancellationToken.None;
                var calls=new List<string>();
                var tr=new Translator((s,j,c)=>{calls.Add(s);return j?"日文译文":"英文译文";});
                using(var engine=new Ocr())
                using(var image=Sample()){
                    TestAuto(engine);
                    using(var scene=new Bitmap(960,360))
                    using(var paint=Graphics.FromImage(scene))
                    using(var bg=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,960,360),Color.FromArgb(30,65,90),Color.FromArgb(64,41,60),25f))
                    using(var font=new Font("Segoe UI",34,GraphicsUnit.Pixel)){
                        paint.FillRectangle(bg,0,0,960,360);
                        for(int j=0;j<18;j++)using(var glow=new SolidBrush(Color.FromArgb(18,172,220,230)))
                            paint.FillEllipse(glow,j*57-45,(j*71)%306,104,92);
                        paint.DrawString("Thank you!",font,Brushes.White,395,205);paint.Flush();
                        var read=engine.Read(scene,false,token,true,true);
                        var local=new Translator().Translate(read,Language.Auto,false,false,token,true);
                        Verify(local.Any(l=>l.Chinese=="谢谢"&&Math.Abs(l.Box.Left-395)<20),"patterned background subtitle OCR and offline translation");
                        var blocks=PlainSubtitles.Layout(local.Where(l=>l.Chinese!=null).ToList(),new Rectangle(Point.Empty,scene.Size),new Rectangle(Point.Empty,scene.Size),28);
                        PlainSubtitles.Draw(paint,blocks);paint.Flush();scene.Save(PreviewPath("plain16"),System.Drawing.Imaging.ImageFormat.Png);
                        paint.FillRectangle(bg,0,0,960,360);paint.Flush();
                        Verify(engine.Read(scene,false,token,true,true).Count==0,"cleared subtitle on gradient background");
                    }
                    var t=Stopwatch.StartNew();
                    var input=engine.Read(image,false,token);
                    using(var demo=new Example(true, Language.Auto))
                    using(var test=demo.Sample()){
                        var sample=engine.Read(test,false,token);
                        foreach(var item in sample)Console.WriteLine("DEMO "+item.Box+" "+item.Text);
                        Verify(sample.Count==4 && sample[0].Text=="New Game" && sample[1].Text=="Load Game","menu word grouping");
                        var labels=tr.Translate(sample,Language.Auto,true,false,token);
                        TestCover(test,labels,true,"menu");
                        Verify(Ocr.MergeWords(new[]{new Rectangle(10,5,40,20),new Rectangle(110,6,40,22)}).Count()==2,"separate columns");
                    }
                    using(var demo=new Example(false, Language.Auto))
                    using(var test=demo.Sample()){
                        var sample=engine.Read(test,false,token);
                        Verify(sample.Count==1 && sample[0].Text.Contains("castle gate"),"story OCR");
                        var story=new Translator((s,j,c)=>"找到城堡大门的钥匙。");
                        TestCover(test,story.Translate(sample,Language.Auto,false,true,token),false,"dialogue");
                    }
                    using(var test=new Bitmap(560,150)){
                        var wrapped=new List<Line>{
                            new Line(new Rectangle(96,33,368,39),"Before you leave this place,"),
                            new Line(new Rectangle(83,78,394,38),"find the key to the castle gate.")};
                        using(var g=Graphics.FromImage(test))
                        using(var f=new Font("Segoe UI",26,GraphicsUnit.Pixel)){
                            g.Clear(Color.FromArgb(35,48,63));
                            foreach(var row in wrapped)g.DrawString(row.Text,f,Brushes.White,row.Box.Location);
                        }
                        var story=new Translator((s,j,c)=>"离开这里之前，请先找到能打开城堡大门的钥匙。");
                        var whole=story.Translate(wrapped,Language.Auto,false,true,token);
                        Verify(whole.Count==1 && wrapped.All(l=>whole[0].Box.Contains(l.Box)),"two-line story covers both source rows");
                        TestCover(test,whole,false,"wrapped");
                    }
                    foreach(var line in input)Console.WriteLine(line.Box+" "+line.Text);
                    Verify(input.Count==4 && input[0].Text=="Find the key to the castle gate." &&
                        input[1].Text=="村の外に出ると危険です。","mixed OCR in "+t.ElapsedMilliseconds+"ms");
                    var result=tr.Translate(input,Language.Auto,true,true,token);
                    Verify(result[2].Chinese=="读取存档" && result[3].Chinese=="设置","custom menu glossary");
                    tr.Translate(input,Language.Auto,true,true,token);
                    Verify(calls.Count==2,"two languages, no duplicate requests");
                    var lines=new List<Line>{new Line(Rectangle.Empty,"The castle"),new Line(Rectangle.Empty,"is far away.")};
                    tr.Translate(lines,Language.English,false,true,token);
                    Verify(calls.Last()=="The castle is far away.","wrapped sentence");
                    tr.Translate(new List<Line>{new Line(Rectangle.Empty,"do not send")},Language.Auto,false,false,token);
                    Verify(calls.Count==3,"offline mode");
                    t.Restart();
                    var en=engine.Read(image,true,token);
                    Verify(en.Any(l=>l.Text=="Load Game"),"English-specific OCR");
                    t.Restart();
                    engine.Read(image,false,token);
                    Console.WriteLine("Warm OCR: "+t.ElapsedMilliseconds+"ms");
                    
                    if(args.Contains("online")){
                        var real=new Translator();
                        var live=real.Translate(input,Language.Auto,true,true,token);
                        foreach(var line in live)Console.WriteLine(line.Text+" => "+line.Chinese);
                        Verify(live[0].Chinese.Contains("钥匙") && live[1].Chinese.Contains("危险"),"online EN / JA -> ZH");
                    }
                    if(args.Contains("desktop"))TestDesktop(image,result);
                }
                return 0;
            }catch(Exception e){ Console.Error.WriteLine(e);return 1; }
        }
    }
}
