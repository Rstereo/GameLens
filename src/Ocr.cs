using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace GameLens
{
    internal sealed class Line
    {
        public Rectangle Box;
        public string Text;
        public string Chinese;
        public Line(Rectangle box, string text) { Box=box; Text=text; }
    }

    // Horizontal DB text detection and CTC recognition. Nothing on disk receives the frame.
    internal sealed class Ocr : IDisposable
    {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
        static extern bool SetDllDirectory(string directory);

        static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
        InferenceSession detect, multi, english;
        readonly Dictionary<InferenceSession,string[]> alphabets=new Dictionary<InferenceSession,string[]>();
        readonly float[,] table = new float[6,256];
        public Ocr()
        {
            SetDllDirectory(Path.Combine(Root, "lib"));
            float[] mean={0.485f,0.456f,0.406f}, std={0.229f,0.224f,0.225f};
            for(int i=0;i<256;i++)
                for(int c=0;c<3;c++){
                    table[c,i]=(i/255f-mean[c])/std[c];
                    table[c+3,i]=i/127.5f-1f;
                }
            detect=Open("detect");
        }

        InferenceSession Open(string name)
        {
            using(var opts=new SessionOptions()){
                opts.IntraOpNumThreads=Math.Max(1,Math.Min(4, Environment.ProcessorCount/2));
                opts.InterOpNumThreads=1;
                opts.EnableCpuMemArena=false;
                opts.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
                opts.AddSessionConfigEntry("session.inter_op.allow_spinning","0");
                var session = new InferenceSession(Path.Combine(Root,"models",name+".onnx"),opts);
                if(name!="detect"){
                    var dict=session.ModelMetadata.CustomMetadataMap["character"].TrimEnd('\r','\n').Split('\n');
                    alphabets[session]=new[]{""}.Concat(dict).Concat(new[]{" "}).ToArray();
                }
                return session;
            }
        }
        public void Dispose()
        {
            if(detect!=null) detect.Dispose();
            if(multi!=null) multi.Dispose();
            if(english!=null) english.Dispose();
        }
        unsafe float[] Infer(InferenceSession model,Bitmap source,Rectangle crop,int width,int height,bool det,bool enhance=false)
        {
            int plane=width*height, c=det?0:3;
            float[] input=new float[3*plane];
            using(var scaled=new Bitmap(width,height,PixelFormat.Format32bppArgb)){
                using(var g=Graphics.FromImage(scaled)){
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(source,new Rectangle(0,0,width,height),crop,GraphicsUnit.Pixel);
                }
                var bits=scaled.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{
                    for(int y=0;y<height;y++){
                        byte* p=(byte*)bits.Scan0+y*bits.Stride;
                        for(int x=0,i=y*width;x<width;x++,i++,p+=4){
                            if(enhance){
                                int lum=(p[0]*29+p[1]*150+p[2]*77)>>8;
                                float v=table[3,Math.Max(0,Math.Min(255,(lum-128)*2+128))];
                                input[i]=input[plane+i]=input[plane*2+i]=v;continue;
                            }
                            input[i]=table[c,p[0]];
                            input[plane+i]=table[c+1,p[1]];
                            input[plane*2+i]=table[c+2,p[2]];
                        }
                    }
                }finally{scaled.UnlockBits(bits);}
            }
            var tensor=new DenseTensor<float>(input,new int[]{1,3,height,width},false);
            var item=NamedOnnxValue.CreateFromTensor(model.InputMetadata.Keys.First(),tensor);
            using(var results=model.Run(new[]{item})){
                var output=(DenseTensor<float>)results.First().AsTensor<float>();
                return output.Buffer.ToArray();
            }
        }

        static IEnumerable<Rectangle> Boxes(float[] score,int w,int h,Size image)
        {
            // Connected regions in the detector's shrunken probability map. Expand the
            // shrunken rectangles back to line height before the recognition pass.
            int[] queue=new int[score.Length];
            var found=new List<Rectangle>();
            for(int start=0; start<score.Length; start++){
                if(score[start]<0.30f) continue;
                int x0=w, y0=h, x1=0, y1=0, tail=1;
                float sum=score[start]; score[start]=0; queue[0]=start;
                for(int head=0;head<tail;head++){
                    int i=queue[head], x=i%w, y=i/w;
                    x0=Math.Min(x0,x); x1=Math.Max(x1,x);
                    y0=Math.Min(y0,y); y1=Math.Max(y1,y);
                    for(int yy=Math.Max(y-1,0);yy<=Math.Min(y+1,h-1);yy++)
                        for(int j=yy*w+Math.Max(x-1,0);j<=yy*w+Math.Min(x+1,w-1);j++)
                            if(score[j]>=0.30f){
                                sum+=score[j]; score[j]=0; queue[tail++]=j;
                            }
                }
                int cw=x1-x0+1, ch=y1-y0+1;
                if(tail<16 || ch<3 || cw<4 || cw<ch*0.45 || sum/tail<0.53) continue;
                float pad=(float)(0.79*cw*ch/(cw+ch));
                float dx=image.Width/(float)w,dy=image.Height/(float)h;
                var rect=Rectangle.FromLTRB(Math.Max(0,(int)((x0-pad)*dx)), Math.Max(0,(int)((y0-pad)*dy)),
                    Math.Min(image.Width,(int)Math.Ceiling((x1+1+pad)*dx)),Math.Min(image.Height,(int)Math.Ceiling((y1+1+pad)*dy)));
                if(rect.Width>=7 && rect.Height>=7) found.Add(rect);
            }
            return MergeWords(found);
        }

        // The detector sometimes returns one box per English word. Only join neighbors
        // with similar baselines and a small horizontal gap, leaving menu columns alone.
        internal static IEnumerable<Rectangle> MergeWords(IEnumerable<Rectangle> regions)
        {
            var rows=new List<Rectangle>();
            foreach(var r in regions.OrderBy(box=>box.Left)){
                int match=-1,nearest=int.MaxValue;
                for(int i=0;i<rows.Count;i++){
                    var b=rows[i];
                    int height=Math.Min(b.Height,r.Height),gap=r.Left-b.Right;
                    int overlap=Math.Min(b.Bottom,r.Bottom)-Math.Max(b.Top,r.Top);
                    if(overlap<height*.67 || Math.Max(b.Height,r.Height)>height*1.65 ||
                       gap>height*.34 || gap< -height*.65 || Math.Abs(gap)>=nearest)continue;
                    match=i;nearest=Math.Abs(gap);
                }
                if(match<0)rows.Add(r);
                else rows[match]=Rectangle.Union(rows[match],r);
            }
            return rows.OrderBy(r=>r.Top+r.Height/2).ThenBy(r=>r.Left);
        }

        string Recognize(InferenceSession rec,Bitmap image,Rectangle crop,bool enhance=false)
        {
            int w=Math.Max(32,Math.Min(1600,(int)Math.Ceiling(48.0*crop.Width/crop.Height/8)*8));
            var scores=Infer(rec,image,crop,w,48,false,enhance);
            var alphabet=alphabets[rec];
            int classes=rec.OutputMetadata.Values.First().Dimensions.Last();
            if(classes<=0) classes=alphabet.Length;
            if(scores.Length%classes!=0 || classes>alphabet.Length) throw new InvalidDataException("模型与字符表不匹配。");
            int last=-1,n=0;
            double confidence=0;
            var result=new System.Text.StringBuilder();
            for(int i=0;i<scores.Length;i+=classes){
                int best=0;
                for(int j=1;j<classes;j++) if(scores[i+j]>scores[i+best]) best=j;
                if(best!=last && best!=0){
                    result.Append(alphabet[best]); confidence+=scores[i+best]; n++;
                }
                last=best;
            }
            if(n==0 || confidence/n<0.61) return "";
            return result.ToString().Trim();
        }

        // Partition padded detector boxes at the midpoint between row centers.
        internal static Rectangle[] SeparateRows(Rectangle[] input){
            var result=(Rectangle[])input.Clone();
            for(int i=0;i<input.Length;i++){
                var a=input[i];int top=a.Top,bottom=a.Bottom;
                foreach(var b in input){
                    int overlap=Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left);
                    if(overlap<Math.Min(a.Width,b.Width)*.25)continue;
                    int cy=a.Top+a.Height/2, by=b.Top+b.Height/2;
                    if(Math.Abs(cy-by)<Math.Min(a.Height,b.Height)*.55)continue;
                    int mid=(cy+by)/2;
                    if(cy<by && b.Top<=a.Bottom+4)bottom=Math.Min(bottom,mid-1);
                    if(cy>by && b.Bottom>=a.Top-4)top=Math.Max(top,mid+1);
                }
                if(bottom-top>=7)result[i]=Rectangle.FromLTRB(a.Left,top,a.Right,bottom);
            }
            return result;
        }
        // Cache only text and an exact-pixel fingerprint, never screenshots.
        readonly Dictionary<Tuple<Rectangle,bool,ulong>,string> recent=new Dictionary<Tuple<Rectangle,bool,ulong>,string>();
        static unsafe ulong Pixels(Bitmap b,Rectangle r){
            var bits=b.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                unchecked{
                    ulong hash=14695981039346656037UL;
                    for(int y=0;y<r.Height;y++){
                        uint* row=(uint*)((byte*)bits.Scan0+y*bits.Stride);
                        for(int x=0;x<r.Width;x++)hash=(hash^row[x])*1099511628211UL;
                    }
                    return hash;
                }
            }finally{b.UnlockBits(bits);}
        }
        // Trim only truly uniform margins. Preserve the original detector scale and
        // enough surrounding pixels for the detector's receptive field.
        internal static unsafe Rectangle Content(Bitmap image){
            var full=new Rectangle(Point.Empty,image.Size);
            int left=image.Width,right=-1,top=image.Height,bottom=-1;
            var bits=image.LockBits(full,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try{
                int bg=(*(int*)bits.Scan0)&0xffffff;
                for(int y=0;y<full.Height;y++){
                    int* row=(int*)((byte*)bits.Scan0+y*bits.Stride);
                    int a=0,b=full.Width-1;
                    while(a<=b && (row[a]&0xffffff)==bg)a++;
                    if(a>b)continue;
                    while(b>a && (row[b]&0xffffff)==bg)b--;
                    left=Math.Min(left,a);right=Math.Max(right,b);top=Math.Min(top,y);bottom=y;
                    if(y==Math.Min(48,full.Height/4) && right-left>full.Width*.9)return full;
                }
            }finally{image.UnlockBits(bits);}
            if(right<left)return Rectangle.Empty;
            var box=Rectangle.FromLTRB(left,top,right+1,bottom+1);
            box.Inflate(96,96);
            return Rectangle.Intersect(full,box);
        }
        readonly Queue<Tuple<Rectangle,bool,ulong>> order=new Queue<Tuple<Rectangle,bool,ulong>>();
        public List<Line> Read(Bitmap image,bool englishOnly,CancellationToken token,bool prioritizeDialogue=false,bool auto=false)
        {
            double scale=Math.Min(1.6,Math.Min((auto?960.0:1216.0)/Math.Max(image.Width,image.Height),
                                              Math.Sqrt(880000.0/image.Width/image.Height)));
            var scan=Content(image);
            if(scan.IsEmpty)return new List<Line>();
            int w=32*Math.Max(1,(int)Math.Round(scan.Width*scale/32));
            int h=32*Math.Max(1,(int)Math.Round(scan.Height*scale/32));
            var prob=Infer(detect,image,scan,w,h,true);
            if(prob.Length!=w*h) throw new InvalidDataException("检测模型输出尺寸不符。");
            var lines=new List<Line>();
            var candidates=Boxes(prob,w,h,scan.Size).Select(r=>{r.Offset(scan.Location);return r;});
            if(prioritizeDialogue)candidates=candidates.OrderByDescending(b=>b.Top>image.Height*.55);
            int retries=2;
            foreach(Rectangle rect in SeparateRows(candidates.Take(32).ToArray())){
                token.ThrowIfCancellationRequested();
                if(englishOnly && english==null) english=Open("english");
                if(!englishOnly && multi==null) multi=Open("multi");
                string text;
                var key=Tuple.Create(rect,englishOnly,Pixels(image,rect));
                if(!recent.TryGetValue(key,out text)){
                    text=Recognize(englishOnly?english:multi,image,rect);
                    if(text.Length==0 && rect.Width>=rect.Height*2 && retries>0){
                        retries--;
                        token.ThrowIfCancellationRequested();
                        text=Recognize(englishOnly?english:multi,image,rect,true);
                    }
                    if(recent.Count>=128)recent.Remove(order.Dequeue());
                    order.Enqueue(key);
                    recent[key]=text;
                }
                if(TextFilter.Accept(text)) lines.Add(new Line(rect,text));
            }
            return lines;
        }
    }
}

