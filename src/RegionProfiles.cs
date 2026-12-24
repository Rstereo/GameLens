
using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
namespace GameLens {
    static class RegionProfiles {
        static string FileFor(IntPtr hwnd){
            uint pid;Win.GetWindowThreadProcessId(hwnd,out pid);
            string executable;
            using(var p=Process.GetProcessById((int)pid)){try{executable=p.MainModule.FileName;}catch{executable=p.ProcessName;}}
            string key;using(var sha=SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(executable.ToLowerInvariant()))).Replace("-","");
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameLens","profiles");
            return Path.Combine(dir,key+".txt");
        }
        public static List<PickRegion> Load(IntPtr hwnd){
            var file=FileFor(hwnd);var list=new List<PickRegion>();if(!File.Exists(file))return list;
            var c=Win.Client(hwnd);
            foreach(var row in File.ReadAllLines(file)){
                string[] a=row.Split(',');if(a.Length!=6)continue;
                double[] v=new double[4];bool ok=true;for(int i=0;i<4;i++)ok &= double.TryParse(a[i],NumberStyles.Float,CultureInfo.InvariantCulture,out v[i])&&!double.IsNaN(v[i])&&!double.IsInfinity(v[i])&&v[i]>=0&&v[i]<=1;
                if(!ok)continue;
                var r=new Rectangle(c.X+(int)Math.Round(c.Width*v[0]),c.Y+(int)Math.Round(c.Height*v[1]),(int)Math.Round(c.Width*v[2]),(int)Math.Round(c.Height*v[3]));
                if(c.Contains(r)&&r.Width>=20&&r.Height>=12)list.Add(new PickRegion(r,a[4]=="1",a[5]=="1"));
            }return list;
        }
        public static void Save(IntPtr hwnd,List<PickRegion> regions){
            var file=FileFor(hwnd);Directory.CreateDirectory(Path.GetDirectoryName(file));var c=Win.Client(hwnd);
            var lines=new List<string>();foreach(var r in regions){
                double[] v={(double)(r.Box.X-c.X)/c.Width,(double)(r.Box.Y-c.Y)/c.Height,(double)r.Box.Width/c.Width,(double)r.Box.Height/c.Height};
                lines.Add(String.Join(",",Array.ConvertAll(v,x=>x.ToString("R",CultureInfo.InvariantCulture)))+","+(r.Menu?1:0)+","+(r.Ignore?1:0));
            }File.WriteAllLines(file,lines,Encoding.UTF8);
        }
    }
}
