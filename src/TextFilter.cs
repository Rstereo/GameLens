
using System;
using System.Linq;
using System.Text.RegularExpressions;
namespace GameLens{
    static class TextFilter{
        static readonly Regex Letters=new Regex(@"[a-zA-Z\u3040-\u30ff\u3400-\u9fff\uff66-\uff9f]");
        static readonly Regex Key=new Regex(@"^(?:[A-Z]|F\d{1,2}|ESC|TAB|SHIFT|CTRL|ALT|ENTER|SPACE|L[123BTS]|R[123BTS]|HP|MP|XP|FPS|DPS|LV|LVL|AP|SP|[0-9]+)(?:[\s+:/%-]+(?:[A-Z]|F\d{1,2}|ESC|TAB|SHIFT|CTRL|ALT|ENTER|SPACE|L[123BTS]|R[123BTS]|HP|MP|XP|FPS|DPS|LV|LVL|AP|SP|[0-9]+))*%?$",RegexOptions.IgnoreCase);
        public static bool Accept(string text){
            if(String.IsNullOrWhiteSpace(text))return false;
            var s=text.Normalize(System.Text.NormalizationForm.FormKC).Trim();
            if(Key.IsMatch(s) || Letters.Matches(s).Count==0)return false;
            int chars=s.Count(c=>!Char.IsWhiteSpace(c));
            int letters=Letters.Matches(s).Count;
            return letters>=2 && letters*3>=chars;
        }
        public static bool Adjacent(Line a,Line b){
            if(a.Box.IsEmpty&&b.Box.IsEmpty)return true;
            var x=a.Box;var y=b.Box;int h=Math.Max(1,Math.Min(x.Height,y.Height));
            int overlap=Math.Min(x.Right,y.Right)-Math.Max(x.Left,y.Left);
            int gap=y.Top-x.Bottom;
            bool likelySentence=a.Text.EndsWith(",")||a.Text.EndsWith("、");
            return likelySentence&&gap>=-h/4&&gap<=h*.80&&overlap>=Math.Min(x.Width,y.Width)*.45&&Math.Abs(x.Left-y.Left)<h*3;
        }
    }
}
