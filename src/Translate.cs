using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Threading;
using System.Drawing;

namespace GameLens
{
    internal enum Language { Auto, English, Japanese }
    internal sealed class TranslationException : Exception
    {
        public TranslationException(string message):base(message){}
    }
    internal sealed class Translator
    {
        static readonly Regex JP=new Regex(@"[\u3040-\u30ff\u3400-\u9fff\uff66-\uff9f]",RegexOptions.Compiled);
        static readonly Regex EN=new Regex("[a-zA-Z]",RegexOptions.Compiled);
        static readonly Regex Spaces=new Regex(@"\s+",RegexOptions.Compiled);
        static readonly Regex EndPunctuation=new Regex(@"[。.！!？?…]+$",RegexOptions.Compiled);
        readonly Dictionary<string,string> terms=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> memo=new Dictionary<string,string>();
        readonly Queue<string> fifo=new Queue<string>();
        readonly Func<string,bool,CancellationToken,string> fetch;
        DateTime nextRequest;
        public Translator(Func<string,bool,CancellationToken,string> web=null)
        {
            fetch=web??Request;
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"词表.txt");
            if(!File.Exists(path)) return;
            foreach(string row in File.ReadLines(path,Encoding.UTF8)){
                var kv=row.Split(new[]{'='},2);
                if(!row.StartsWith("#") && kv.Length==2 && kv[1].Trim().Length>0)
                    foreach(var key in kv[0].Split('|')) terms[Normalize(key)]=kv[1].Trim();
            }
        }
        static string Normalize(string s){
            string t=Spaces.Replace(s.Normalize(NormalizationForm.FormKC).Trim()," ").Replace('’',(char)39);
            t=EndPunctuation.Replace(t,"").Trim();
            if(t.Length>=2 && ("「『“\"".IndexOf(t[0])>=0) && "」』”\"".IndexOf(t[t.Length-1])>=0)
                t=EndPunctuation.Replace(t.Substring(1,t.Length-2).Trim(),"").Trim();
            return Regex.Replace(t,@"(?<=[ぁ-ヿ一-鿿]) +(?=[ぁ-ヿ一-鿿])","");
        }
        static string Request(string input,bool japanese,CancellationToken token)
        {
            // Isolate the fixed HTTPS endpoint and send form data over stdin. No game text
            // appears in the process command line. -q ignores any user curl configuration.
            var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lib","curl.exe");
            var pinfo=new ProcessStartInfo(file,
                "-q --silent --fail --connect-timeout 4 --max-time 8 --max-filesize 131072 --data-binary @- https://xiaoapi.cn/v1/zs_fanyi.php"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
                StandardOutputEncoding=new UTF8Encoding(false),WorkingDirectory=Path.GetDirectoryName(file)
            };
            var body="type=qqfy&from="+Uri.EscapeDataString(japanese?"日语":"英文")+
                     "&to="+Uri.EscapeDataString("中文")+"&msg="+Uri.EscapeDataString(input);
            token.ThrowIfCancellationRequested();
            string response;
            using(var proc=Process.Start(pinfo))
            using(token.Register(delegate{try{if(!proc.HasExited)proc.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
                var read=proc.StandardOutput.ReadToEndAsync();
                byte[] data=Encoding.ASCII.GetBytes(body);
                proc.StandardInput.BaseStream.Write(data,0,data.Length);
                proc.StandardInput.Close();
                if(!proc.WaitForExit(10000)){
                    try{proc.Kill();}catch(InvalidOperationException){}
                    throw new TranslationException("翻译超时，请检查网络。");
                }
                token.ThrowIfCancellationRequested();
                if(proc.ExitCode!=0) throw new TranslationException("联网翻译暂时不可用，稍后重试。");
                response=read.GetAwaiter().GetResult();
            }
            try{
                var json=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(response);
                if(json!=null && json.ContainsKey("code") && Convert.ToString(json["code"])=="200" && json.ContainsKey("msg")){
                    var s=(Convert.ToString(json["msg"])??"").Trim().Replace("\r","");
                    if(s.Length>0 && s.Length<8192) return s;
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
            throw new TranslationException("翻译服务未返回译文，稍后重试。");
        }
        void Remember(string key,string value)
        {
            if(!memo.ContainsKey(key)){
                if(fifo.Count>=800) memo.Remove(fifo.Dequeue());
                fifo.Enqueue(key);
            }
            memo[key]=value;
        }
        void Batch(List<Line> group, bool japanese,CancellationToken token)
        {
            var text=String.Join("\n",group.Select(x=>x.Text));
            int wait=(int)(nextRequest-DateTime.UtcNow).TotalMilliseconds;
            if(wait>0 && token.WaitHandle.WaitOne(wait))token.ThrowIfCancellationRequested();
            nextRequest=DateTime.UtcNow.AddMilliseconds(750);
            string translation=fetch(text,japanese,token);
            token.ThrowIfCancellationRequested();
            string[] values=translation.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
            if(values.Length!=group.Count){
                if(group.Count==1)values=new[]{translation.Replace("\n"," ")};
                else {foreach(var line in group)Batch(new List<Line>{line},japanese,token);return;}
            }
            for(int i=0;i<group.Count;i++)
                Remember((japanese?"ja|":"en|")+group[i].Text, values[i].Trim());
        }

        public List<Line> Translate(List<Line> input,Language lang,bool menu,bool online,CancellationToken token,bool auto=false)
        {
            var lines=new List<Line>();
            foreach(var l in input){
                if(!TextFilter.Accept(l.Text))continue;
                string t=Spaces.Replace(l.Text," ").Trim();
                if(t.Length>0)lines.Add(new Line(l.Box,t));
            }
            if(!auto && !menu && lines.Count>1){
                var groups=new List<List<Line>>();
                foreach(var line in lines.OrderBy(l=>l.Box.Top).ThenBy(l=>l.Box.Left)){
                    var group=groups.FirstOrDefault(g=>TextFilter.Adjacent(g.Last(),line));
                    if(group==null){group=new List<Line>();groups.Add(group);}group.Add(line);
                }
                lines=groups.Select(g=>{
                    bool ja=lang==Language.Japanese || (lang==Language.Auto && g.Any(l=>JP.IsMatch(l.Text)));
                    return new Line(g.Select(x=>x.Box).Aggregate(Rectangle.Union),String.Join(ja?"":" ",g.Select(x=>x.Text)));
                }).ToList();
            }
            if(lines.Sum(l=>l.Text.Length)>1800) throw new TranslationException("文字太多，请缩小选区。");
            var pending=new Dictionary<Line,string>();
            foreach(var l in lines){
                string value;
                if(terms.TryGetValue(Normalize(l.Text),out value)){l.Chinese=value; continue;}
                bool ja=lang==Language.Japanese || (lang==Language.Auto && JP.IsMatch(l.Text));
                string key=(ja?"ja|":"en|")+l.Text;
                if(memo.TryGetValue(key,out value)) l.Chinese=value;
                else if(online) pending[l]=key;
            }
            foreach(var group in pending.GroupBy(p=>p.Value.StartsWith("ja|",StringComparison.Ordinal))){
                var batch=new List<Line>(); int count=0;
                foreach(var l in group.GroupBy(p=>p.Value).Select(g=>g.First().Key)){
                    token.ThrowIfCancellationRequested();
                    if(batch.Count>0 && (count+l.Text.Length>760)){
                        Batch(batch,group.Key,token);
                        batch.Clear();count=0;
                    }
                    batch.Add(l);count+=l.Text.Length+1;
                }
                if(batch.Count>0)Batch(batch,group.Key,token);
            }
            foreach(var p in pending)p.Key.Chinese=memo[p.Value];
            return lines;
        }
    }
}
