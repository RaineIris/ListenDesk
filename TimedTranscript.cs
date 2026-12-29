using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
namespace ListenDesk {
 // Word times refer to actual decoded PCM seconds, not proportional estimates.
 internal sealed class SpeechWord {
  public string Text; public double Start, End;
  public SpeechWord(string text,double start,double end){Text=text;Start=start;End=end;}
 }
 internal sealed class RawWord {
  public int Start, End; public double AudioStart, AudioEnd;
 }
 internal static class TranscriptTiming {
  // A strict mapping permits punctuation-only transformations, but rejects
  // altered/omitted content rather than highlighting a wrong line.
  static bool Spoken(char c){return char.IsLetterOrDigit(c);}
  public static List<RawWord> Match(string raw,IList<SpeechWord> words){
   if(raw==null||words==null||words.Count==0)return null;
   int pos=0;double last=0;var result=new List<RawWord>();
   foreach(var word in words){
    if(word==null||string.IsNullOrEmpty(word.Text)||double.IsNaN(word.Start)||double.IsNaN(word.End)||double.IsInfinity(word.Start)||double.IsInfinity(word.End)||word.Start<last-.025||word.End<word.Start)return null;
    int first=-1;foreach(char ch in word.Text){
     if(!Spoken(ch))continue;
     while(pos<raw.Length&&!Spoken(raw[pos]))pos++;
     if(pos==raw.Length||char.ToUpperInvariant(raw[pos])!=char.ToUpperInvariant(ch))return null;
     if(first<0)first=pos;pos++;
    }
    if(first<0)continue;
    result.Add(new RawWord{Start=first,End=pos,AudioStart=word.Start,AudioEnd=word.End});last=word.End;
   }
   while(pos<raw.Length&&!Spoken(raw[pos]))pos++;
   return pos==raw.Length&&result.Count>0?result:null;
  }

  // Prepared text can expand an explicitly spoken replacement such as AI ->
  // 人工智能. Match actual alignment to that transcript first, then map the
  // normalized spoken characters back to the original visible text. All
  // tokens of a known replacement share its original source range.
  public static List<RawWord> MatchPrepared(string raw,string prepared,IList<SpeechWord> words){
   var direct=Match(raw,words);if(direct!=null)return direct;
   var timed=Match(prepared,words);
   if(timed==null||string.IsNullOrEmpty(raw)||string.IsNullOrEmpty(prepared)||raw.Length>512||prepared.Length>1024)return null;
   var a=new List<int>();var b=new List<int>();
   for(int i=0;i<raw.Length;i++)if(Spoken(raw[i]))a.Add(i);
   for(int i=0;i<prepared.Length;i++)if(Spoken(prepared[i]))b.Add(i);
   if(a.Count==0||b.Count==0)return null;
   var dp=new int[a.Count+1,b.Count+1];
   for(int i=a.Count-1;i>=0;i--)for(int j=b.Count-1;j>=0;j--)
    dp[i,j]=char.ToUpperInvariant(raw[a[i]])==char.ToUpperInvariant(prepared[b[j]])?1+dp[i+1,j+1]:Math.Max(dp[i+1,j],dp[i,j+1]);
   // Refuse heavily rewritten passages, where an inferred source match
   // would be unreliable.
   if(dp[0,0]<Math.Min(a.Count,b.Count)*.55&&!(raw.Any(c=>c>='0'&&c<='9')&&prepared==SpeechText.PrepareMandarin(raw)))return null;
   int[] pos=new int[prepared.Length],end=new int[prepared.Length];
   for(int i=0;i<pos.Length;i++)pos[i]=-1;
   int x=0,y=0;
   while(x<a.Count||y<b.Count){
    if(x<a.Count&&y<b.Count&&char.ToUpperInvariant(raw[a[x]])==char.ToUpperInvariant(prepared[b[y]])&&dp[x,y]==dp[x+1,y+1]+1){
     pos[b[y]]=a[x];end[b[y]]=a[x]+1;x++;y++;continue;
    }
    int ax=x,by=y;
    while(x<a.Count||y<b.Count){
     if(x<a.Count&&y<b.Count&&char.ToUpperInvariant(raw[a[x]])==char.ToUpperInvariant(prepared[b[y]])&&dp[x,y]==dp[x+1,y+1]+1)break;
     if(x<a.Count&&(y==b.Count||dp[x+1,y]>=dp[x,y+1]))x++;else y++;
    }
    if(by<y){
     // A replacement must correspond to an actual source span, or it is
     // ambiguous. Do not invent an offset for inserted spoken content.
     if(ax==x)return null;
     for(int i=by;i<y;i++){pos[b[i]]=a[ax];end[b[i]]=a[x-1]+1;}
    }
   }
   foreach(var w in timed){
    int left=int.MaxValue,right=-1;
    for(int i=w.Start;i<w.End;i++)if(pos[i]>=0){left=Math.Min(left,pos[i]);right=Math.Max(right,end[i]);}
    if(right<0)return null;w.Start=left;w.End=right;
   }
   return timed;
  }
  // Read the current visual line until its final spoken item has completed.
  // Keep previous line in center during a gap; switch when speech resumes.
  public static int ActiveWord(IList<RawWord> words,double seconds){
   if(words==null||words.Count==0)return -1;
   int low=0,high=words.Count;
   while(low<high){int mid=low+(high-low)/2;if(words[mid].AudioStart<=seconds)low=mid+1;else high=mid;}
   return Math.Max(0,low-1);
  }
  public static int LineForOffset(IList<int> lineStarts,int offset){
   if(lineStarts==null||lineStarts.Count==0)return -1;
   int lo=0,hi=lineStarts.Count;while(lo<hi){int mid=lo+(hi-lo)/2;if(lineStarts[mid]<=offset)lo=mid+1;else hi=mid;}return Math.Max(0,lo-1);
  }
 }
}

