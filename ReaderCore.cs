using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security;
using System.Globalization;
namespace ListenDesk{
 class Segment{public int Start,Length,PauseAfterMs;public string Text;}
 static class Segments{
  public static List<Segment> Split(string t){
   var raw=new List<Segment>();int start=0,last=0;int max=210;
   for(int i=0;i<t.Length;i++){
    char c=t[i];if(char.IsWhiteSpace(c)||c=='，'||c=='、'||c==','||c==';')last=i+1;
    bool marker=c=='.'&&i-start<12&&Regex.IsMatch(t.Substring(start,i-start+1),@"^\s*\d{1,4}\.$");
    bool boundary=c=='\n'||c=='\r'||"。！？!?；".IndexOf(c)>=0||(c=='.'&&!marker&&(i+1==t.Length||char.IsWhiteSpace(t[i+1])));
    if(boundary){Add(raw,t,start,i+1);start=i+1;last=start;}
    else if(i-start+1>=max&&!(i+1<t.Length&&char.IsHighSurrogate(t[i])&&char.IsLowSurrogate(t[i+1]))){int end=last>start+90?last:i+1;Add(raw,t,start,end);start=end;last=start;}
   }
   Add(raw,t,start,t.Length);
   // Keep original layout and punctuation, but group short neighboring clauses so TTS has context.
   var a=new List<Segment>();
   foreach(var x in raw){
    if(a.Count>0){
     var prev=a[a.Count-1];int end=prev.Start+prev.Length;
     string gap=t.Substring(end,x.Start-end);
     int total=x.Start+x.Length-prev.Start;

     bool lineBreak=gap.IndexOfAny(new[]{'\r','\n'})>=0;
     if(!lineBreak&&total<=132){
      prev.Length=total;prev.Text=t.Substring(prev.Start,prev.Length);continue;
     }
    }
    a.Add(new Segment{Start=x.Start,Length=x.Length,Text=x.Text});
   }
   // Real line boundaries are kept separate even when both lines are short.
   // The source text and offsets remain untouched; pause metadata is for playback only.
   for(int j=0;j+1<a.Count;j++){
    int end=a[j].Start+a[j].Length;string gap=t.Substring(end,a[j+1].Start-end);
    int breaks=Regex.Matches(gap,@"\r\n|\r|\n").Count;
    a[j].PauseAfterMs=breaks>=2?420:breaks==1?220:0;
   }
   return a;
  }
  public static List<Segment> SplitEdge(string t){
   // Consolidate very short headings/dialogue with adjacent text, reducing network round-trips.
   // Original source positions (including internal line breaks) remain intact.
   var original=Split(t);var a=new List<Segment>();foreach(var x in original){if(a.Count>0){var prev=a[a.Count-1];int len=x.Start+x.Length-prev.Start;if(len<=145&&(prev.Length<25||x.Length<25)){prev.Length=len;prev.Text=t.Substring(prev.Start,len);prev.PauseAfterMs=x.PauseAfterMs;continue;}}a.Add(new Segment{Start=x.Start,Length=x.Length,Text=x.Text,PauseAfterMs=x.PauseAfterMs});}return a;
  }
  static void Add(List<Segment> a,string t,int s,int e){
   while(s<e&&char.IsWhiteSpace(t[s]))s++;while(e>s&&char.IsWhiteSpace(t[e-1]))e--;
   if(e>s)a.Add(new Segment{Start=s,Length=e-s,Text=t.Substring(s,e-s)});
  }
 }
 // Appends only the silence missing from the requested line/paragraph pause.
 // This creates actual PCM silence in the cached clip, not an asynchronous playback delay.
 static class WaveTiming{
  struct Info{public int Data,Size,Rate,ByteRate,Align;public bool Pcm16;}
  static bool Read(byte[] w,out Info f){
   f=new Info();if(w==null||w.Length<44||Encoding.ASCII.GetString(w,0,4)!="RIFF"||Encoding.ASCII.GetString(w,8,4)!="WAVE")return false;
   bool format=false,data=false;
   for(int i=12;i+8<=w.Length;){int n=BitConverter.ToInt32(w,i+4);if(n<0||i+8L+n+(n&1)>w.Length)return false;string tag=Encoding.ASCII.GetString(w,i,4);
    if(tag=="fmt "&&n>=16){f.Rate=BitConverter.ToInt32(w,i+12);f.ByteRate=BitConverter.ToInt32(w,i+16);f.Align=BitConverter.ToUInt16(w,i+20);f.Pcm16=BitConverter.ToUInt16(w,i+8)==1&&BitConverter.ToUInt16(w,i+10)==1&&BitConverter.ToUInt16(w,i+22)==16&&f.Align==2;format=true;}
    if(tag=="data"){f.Data=i+8;f.Size=n;data=true;}if(format&&data)break;i+=8+n+(n&1);
   }
   return format&&data&&f.Rate>0&&f.ByteRate>0&&f.Align>0;
  }
  public static byte[] Wav(byte[] pcm,int rate){if(pcm==null||pcm.Length<2||(pcm.Length&1)!=0||rate<8000||rate>96000)throw new InvalidDataException("无效语音。");using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+pcm.Length);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(pcm.Length);w.Write(pcm);return m.ToArray();}}
  public static double DurationSeconds(byte[] wav){Info f;if(Read(wav,out f))return f.Size/(double)f.ByteRate;return wav==null?0:Math.Max(0,wav.Length-44)/48000.0;}
  // Pitch-preserving overlap/add. Use a fixed synthesis timeline and a scaled
  // playback copy, so a speed change never discards prepared speech.
  public static byte[] StretchSpeech(byte[] wav,double speed,out double scale){
   scale=1;Info f;if(Math.Abs(speed-1)<.001||!Read(wav,out f)||!f.Pcm16)return wav;
   int n=f.Size/2,target=Math.Max(1,(int)Math.Round(n/speed));scale=target/(double)n;
   int frame=Math.Max(48,f.Rate/40),hop=frame/2,overlap=frame-hop,search=Math.Max(4,f.Rate/200);
   if(n<frame*2||target<frame){var tiny=new byte[target*2];for(int i=0;i<target;i++){int j=Math.Min(n-1,(int)(i*speed));Buffer.BlockCopy(wav,f.Data+2*j,tiny,i*2,2);}return WaveTiming.Wav(tiny,f.Rate);}
   var src=new short[n];Buffer.BlockCopy(wav,f.Data,src,0,f.Size);var dst=new short[target];Array.Copy(src,dst,Math.Min(frame,target));
   for(int pos=hop;pos<target;pos+=hop){int nominal=Math.Min(n-frame,Math.Max(0,(int)Math.Round(pos*speed))),lo=Math.Max(0,nominal-search),hi=Math.Min(n-frame,nominal+search),best=nominal;double score=-2;
    int count=Math.Min(overlap,target-pos);for(int j=lo;j<=hi;j+=Math.Max(1,f.Rate/6000)){double ab=0,aa=1,bb=1;for(int k=0;k<count;k+=3){double a=dst[pos+k],b=src[j+k];ab+=a*b;aa+=a*a;bb+=b*b;}double c=ab/Math.Sqrt(aa*bb)-.008*Math.Abs(j-nominal)/search;if(c>score){score=c;best=j;}}
    for(int k=0;k<Math.Min(frame,target-pos);k++){if(k<count){double w=(k+1)/(double)(count+1);dst[pos+k]=(short)Math.Round(dst[pos+k]*(1-w)+src[best+k]*w);}else dst[pos+k]=src[best+k];}
   }
   var pcm=new byte[target*2];Buffer.BlockCopy(dst,0,pcm,0,pcm.Length);return WaveTiming.Wav(pcm,f.Rate);
  }
  // Protect syllable onset after removing an aligned contextual preamble. The
  // extra 80ms is PCM silence, not a loading delay. Preserve all target samples.
  public static byte[] TrimContext(byte[] wav,double seconds,int leadMs,out double actualCut,out double addedLead){
   actualCut=addedLead=0;Info f;if(!Read(wav,out f)||!f.Pcm16||seconds<0||double.IsNaN(seconds))return null;
   int cut=(int)Math.Round(seconds*f.Rate)*2,lead=(int)Math.Round(leadMs*f.Rate/1000.0)*2;
   if(cut<0||cut>=f.Size-2||lead<0||lead>f.ByteRate)return null;
   byte[] result=new byte[checked(wav.Length-cut+lead)];int end=f.Data+f.Size;
   Buffer.BlockCopy(wav,0,result,0,f.Data);Buffer.BlockCopy(wav,f.Data+cut,result,f.Data+lead,f.Size-cut);Buffer.BlockCopy(wav,end,result,f.Data+lead+f.Size-cut,wav.Length-end);
   Buffer.BlockCopy(BitConverter.GetBytes(result.Length-8),0,result,4,4);Buffer.BlockCopy(BitConverter.GetBytes(f.Size-cut+lead),0,result,f.Data-4,4);
   actualCut=cut/(double)f.ByteRate;addedLead=lead/(double)f.ByteRate;return result;
  }
  // A reliable text alignment can locate model-generated speech after the last
  // target word. Preserve its ending and natural breath; trim only a long,
  // energetic unaligned tail, and reapply the intended paragraph pause.
  public static byte[] TrimUnscriptedTail(byte[] wav,double alignedEnd,int pauseMs,out bool trimmed){
   trimmed=false;Info f;
   if(!Read(wav,out f)||!f.Pcm16||alignedEnd<=0||double.IsNaN(alignedEnd)||double.IsInfinity(alignedEnd))return wav;
   double duration=f.Size/(double)f.ByteRate;
   if(duration-alignedEnd<.65)return wav;
   int start=(int)Math.Ceiling((alignedEnd+.18)*f.Rate),n=f.Size/2;
   if(start<1||start>=n)return wav;
   int energetic=0,total=0,block=Math.Max(1,f.Rate/50);
   for(int i=start;i+block<=n;i+=block){double energy=0;for(int j=i;j<i+block;j++){double v=BitConverter.ToInt16(wav,f.Data+2*j)/32768.0;energy+=v*v;}total++;if(Math.Sqrt(energy/block)>.025)energetic++;}
   if(energetic<12||total<15)return wav;
   // Keep 180ms beyond the aligned word. A short taper avoids a waveform click.
   int keep=Math.Min(n,(int)Math.Ceiling((alignedEnd+.18)*f.Rate))*2;
   if(keep<=0||keep>=f.Size)return wav;
   int tail=f.Size-keep,end=f.Data+f.Size;
   byte[] result=new byte[wav.Length-tail];
   Buffer.BlockCopy(wav,0,result,0,f.Data+keep);
   Buffer.BlockCopy(wav,end,result,f.Data+keep,wav.Length-end);
   int fade=Math.Min(keep/2,Math.Max(1,f.Rate/100));
   for(int j=0;j<fade;j++){int off=f.Data+keep-2*fade+2*j;short value=(short)(BitConverter.ToInt16(result,off)*(1-(j+1)/(double)fade));Buffer.BlockCopy(BitConverter.GetBytes(value),0,result,off,2);}
   Buffer.BlockCopy(BitConverter.GetBytes(result.Length-8),0,result,4,4);
   Buffer.BlockCopy(BitConverter.GetBytes(keep),0,result,f.Data-4,4);
   trimmed=true;return EnsureTrailingPause(result,pauseMs);
  }
  public static byte[] EnsureTrailingPause(byte[] wav,int milliseconds){
   Info f;if(milliseconds<=0||!Read(wav,out f)||!f.Pcm16||(f.Size&1)!=0||f.Size<2)return wav;
   int target=(int)Math.Min(f.Rate,Math.Max(0,Math.Round(f.Rate*milliseconds/1000.0))),silent=0;
   // Quiet audio already generated by the model counts toward the intentional pause.
   // Use a low threshold to avoid treating a spoken breath or consonant as silence.
   int end=f.Data+f.Size;
   for(int p=end-2;p>=f.Data&&silent<target;p-=2){if(Math.Abs((int)BitConverter.ToInt16(wav,p))>128)break;silent++;}
   int extra=(target-silent)*2;if(extra<=0)return wav;
   byte[] result=new byte[checked(wav.Length+extra)];Buffer.BlockCopy(wav,0,result,0,end);Buffer.BlockCopy(wav,end,result,end+extra,wav.Length-end);
   Buffer.BlockCopy(BitConverter.GetBytes(result.Length-8),0,result,4,4);Buffer.BlockCopy(BitConverter.GetBytes(f.Size+extra),0,result,f.Data-4,4);return result;
  }
 }

}

