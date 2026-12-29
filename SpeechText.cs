using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Collections.Generic;
namespace ListenDesk{
 public static class SpeechText{
  static string Number(int n){if(n<0||n>999)return n.ToString();string d="零一二三四五六七八九";if(n<10)return d[n].ToString();if(n<100)return (n>=20?d[n/10].ToString():"")+"十"+(n%10>0?d[n%10].ToString():"");return n.ToString();}
  static string Digits(string value){return new string(value.Select(c=>"零一二三四五六七八九"[c-'0']).ToArray());}
  static string Cardinal(string value){
   if(value.Length==0)return "";
   if(value.Length>12||(value.Length>1&&value[0]=='0'))return Digits(value);
   long n;if(!long.TryParse(value,out n))return value;if(n==0)return "零";
   string[] unit={"","万","亿"};string result="";bool skipped=false;
   for(int group=2;group>=0;group--){long divisor=(long)Math.Pow(10000,group);int part=(int)(n/divisor%10000);if(part==0){if(result.Length>0)skipped=true;continue;}
    if(result.Length>0&&(skipped||part<1000))result+="零";
    string str="";bool zero=false;string[] small={"","十","百","千"};
    for(int i=3;i>=0;i--){int digit=(part/(int)Math.Pow(10,i))%10;if(digit==0){if(str.Length>0)zero=true;continue;}if(zero){str+="零";zero=false;}str+="零一二三四五六七八九"[digit]+small[i];}
    result+=str+unit[group];skipped=false;
   }
   if(result.StartsWith("一十"))result=result.Substring(1);return result;
  }
  public static string PrepareMandarin(string text){
   string s=Prepare(text);if(!Regex.IsMatch(s,@"[\u3400-\u9fff]"))return s;
   // Expand generic Mandarin numeric notation before synthesis AND alignment.
   // Never change the document's original text; leave foreign identifiers alone.
   s=Regex.Replace(s,@"(?<![A-Za-z0-9])(\d{1,2})[:：](\d{2})(?!\d)",m=>{
    int h=int.Parse(m.Groups[1].Value),mi=int.Parse(m.Groups[2].Value);
    if(h>23||mi>59)return m.Value;
    return Cardinal(h.ToString())+"点"+(mi==0?"整":(mi<10?"零":"")+Cardinal(mi.ToString())+"分");
   });
   s=Regex.Replace(s,@"(?<!\d)(\d{4})(?=年)",m=>Digits(m.Value));
   s=Regex.Replace(s,@"(?<![A-Za-z0-9])(\d+)\.(\d+)(?![A-Za-z0-9])",m=>Cardinal(m.Groups[1].Value)+"点"+Digits(m.Groups[2].Value));
   s=Regex.Replace(s,@"(?<![A-Za-z0-9])([0-9]+)(?![A-Za-z0-9])",m=>Cardinal(m.Value));
   s=Regex.Replace(s,@"(?<=[点分整])\s*[-–—]\s*(?=[零一二三四五六七八九十])","到");
   return s;
  }
  public static string PrepareEdge(string text,string locale=null){
   string s=text??"";bool chinese=locale!=null&&locale.StartsWith("zh",StringComparison.OrdinalIgnoreCase);
   bool east=chinese||(locale!=null&&locale.StartsWith("ja",StringComparison.OrdinalIgnoreCase));
   s=Regex.Replace(s,@"\[([^\]\r\n]+)\]\(https?://[^)\r\n]+\)","$1",RegexOptions.IgnoreCase);
   s=Regex.Replace(s,@"\b(?:EPUB|PSD|TXT|DOCX|PDF|MD|PNG|JPG|JPEG|BMP|GIF)(?:[ \t]*[/／][ \t]*(?:EPUB|PSD|TXT|DOCX|PDF|MD|PNG|JPG|JPEG|BMP|GIF))+\b",m=>Regex.Replace(m.Value,@"[ \t]*[/／][ \t]*",east?"、":", "),RegexOptions.IgnoreCase);
   // A real date, fraction, URL, or path remains intact. Formatting slashes surrounded by spaces are separators.
   s=Regex.Replace(s,@"[ \t]+[/／|｜][ \t]+",east?"、":", ");
   s=Regex.Replace(s,@"(?m)^[ \t]*(?:#{1,6}[ \t]+|[-•●○■◆◇▶►★☆※][ \t]+)","");
   s=Regex.Replace(s,@"(\*\*|__)([^\r\n]+?)\1","$2");
   s=Regex.Replace(s,@"[\x00-\x08\x0B\x0C\x0E-\x1F]"," ");
   s=s.Replace("\r\n","\n").Replace('\r','\n');
   // Newlines retained for Edge prosody, don't manufacture punctuation or remove quotation marks.
   s=Regex.Replace(s,@"[ \t]+"," ").Trim();
   return s.Any(char.IsLetterOrDigit)?s:"";
  }
  public static string Prepare(string text,string locale=null){
   string s=text??"";bool chinese=locale==null?Regex.IsMatch(s,@"[\u3400-\u9fff]"):locale.StartsWith("zh",StringComparison.OrdinalIgnoreCase);
   s=Regex.Replace(s,@"\[([^\]\r\n]+)\]\(https?://[^)\r\n]+\)","$1",RegexOptions.IgnoreCase);
   s=Regex.Replace(s,@"https?://[^\s，。！？、；）]+",chinese?"链接":"link",RegexOptions.IgnoreCase);
   s=Regex.Replace(s,@"(?<!\d)(\d{4})[/／](\d{1,2})[/／](\d{1,2})(?!\d)",chinese?"$1年$2月$3日":"$1, $2, $3");
   s=Regex.Replace(s,@"(?m)^[ \t]*(\d{1,3})[.．、)](?=[ \t]|[\u3400-\u9fff]|$)[ \t]*",m=>chinese?"第"+Number(int.Parse(m.Groups[1].Value))+"项，":"Item "+m.Groups[1].Value+", ");
   s=Regex.Replace(s,@"\b(?:EPUB|PSD|TXT|DOCX|PDF|MD|PNG|JPG|JPEG|BMP|GIF)(?:[ \t]*[/／][ \t]*(?:EPUB|PSD|TXT|DOCX|PDF|MD|PNG|JPG|JPEG|BMP|GIF))+\b",m=>Regex.Replace(m.Value,@"[ \t]*[/／][ \t]*",chinese?"、":", "),RegexOptions.IgnoreCase);
   s=Regex.Replace(s,@"(?i)(?:\b[A-Z]:[/\\]|\\\\)[^\s，。！？；""）]+",chinese?"文件路径":"file path");
   s=Regex.Replace(s,@"(?i)\b(?:[\w.-]+[/\\])+(?:[\w.-]+\.[a-z0-9]{1,7})\b",chinese?"文件路径":"file path");
   s=Regex.Replace(s,@"(?i)\bWindows\s+(\d{1,2})[/／](\d{1,2})\b",chinese?"Windows $1 或 $2":"Windows $1 or $2");
   s=Regex.Replace(s,@"(?i)\b([\w-]+)\.exe\b",chinese?"$1 程序":"$1 application");
   // Dialogue transitions need a small prosodic break, but quoted terms and titles do not.
   if(chinese){
    string quoted=s;
    s=Regex.Replace(s,@"[\u201C\u300C\u300E\u0022]([^\u201C\u201D\u300C\u300D\u300E\u300F\u0022\r\n]+)[\u201D\u300D\u300F\u0022]",m=>{
     string body=m.Groups[1].Value;
     string before=quoted.Substring(Math.Max(0,m.Index-8),Math.Min(8,m.Index));
     string after=quoted.Substring(m.Index+m.Length);
     bool dialogue=body.Length>=5||Regex.IsMatch(body,@"[。！？!?，、；]")||Regex.IsMatch(before,@"(?:说|问|答|道|喊|叫|笑|嘀咕|提醒)$")||Regex.IsMatch(after,@"^(?:他|她|我|你|少年|女孩|男人|女人).{0,6}(?:说|问|答|道|喊|叫|点头|摇头)");
     if(!dialogue)return body;
     bool left=m.Index>0&&char.IsLetterOrDigit(quoted[m.Index-1])&&char.IsLetterOrDigit(body[0]);
     int end=m.Index+m.Length;
     bool right=end<quoted.Length&&char.IsLetterOrDigit(quoted[end])&&char.IsLetterOrDigit(body[body.Length-1]);
     return (left?"，":"")+body+(right?"，":"");
    });
   }

   // Quotes are formatting, not narration; retain apostrophes in English contractions/names.
   s=Regex.Replace(s,@"[\u0022\u00AB\u00BB\u201C\u201D\u201E\u201F\u2039\u203A\u300C\u300D\u300E\u300F\u300A\u300B\u3008\u3009\uFE41\uFE42\uFE43\uFE44\uFF02]","");
   s=Regex.Replace(s,@"(?<![A-Za-z])['\u2018\u2019\uFF07]|['\u2018\u2019\uFF07](?![A-Za-z])","");

   s=Regex.Replace(s,@"[/／\\＼|｜]+",chinese?"、":", ");
   s=Regex.Replace(s,@"(?m)^[ \t]*[-–—•●○■◆◇▶►★☆※]+[ \t]*","");
   s=Regex.Replace(s,@"[*＊#＃_＿~～\u0060]+"," ");
   if(chinese){
    s=Regex.Replace(s,@"\bAI\b","人工智能",RegexOptions.IgnoreCase);
    s=Regex.Replace(s,@"\bOCR\b","文字识别",RegexOptions.IgnoreCase);
    s=Regex.Replace(s,@"\bAPI\b","接口",RegexOptions.IgnoreCase);
    s=Regex.Replace(s,@"\bCPU\b","处理器",RegexOptions.IgnoreCase);
    s=Regex.Replace(s,@"\bGPU\b","显卡",RegexOptions.IgnoreCase);
    s=Regex.Replace(s,@"\b(?:EPUB|PSD|TXT|DOCX|PDF|MD|PNG|JPG|JPEG|BMP|GIF)\b",m=>string.Join(" ",m.Value.ToUpperInvariant().ToCharArray()),RegexOptions.IgnoreCase);
   }
   s=Regex.Replace(s,@"\r?\n+",chinese||(locale!=null&&locale.StartsWith("ja"))?"。":". ");s=Regex.Replace(s,@"\s+"," ").Trim();
   s=Regex.Replace(s,@"[，、,;；:：\s]+(?=[。！？!?])","");
   s=Regex.Replace(s,@"。{2,}","。");
   if(!s.Any(char.IsLetterOrDigit))return "";
   return s;
  }
 }
}
