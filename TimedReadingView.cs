using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
namespace ListenDesk {
 // Layout and scrolling depend only on the actual displayed width.
 // Physical rows retain original display text and UTF-16 source positions.
 internal sealed class TimedReadingView : FrameworkElement {
  string text=""; IList<RawWord> cues; double seconds,duration;bool markerEnabled=false;
  readonly List<int> starts=new List<int>();
  readonly List<FormattedText> rows=new List<FormattedText>();
  double lastWidth=-1; int active=-1;
  const double FontSize=15,Pitch=23,Padding=5;
  Brush marker=new SolidColorBrush(Color.FromRgb(253,235,153));
  public void SetMarker(bool enabled,string color){markerEnabled=enabled;try{marker=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));}catch{}InvalidateVisual();}
  public bool HasExactTiming{get{return cues!=null&&cues.Count>0;}}
  public void SetClip(string value,IList<SpeechWord> times,string prepared=null,double totalDuration=0){
   text=value??"";duration=totalDuration;cues=TranscriptTiming.MatchPrepared(text,prepared??SpeechText.PrepareEdge(text),times);seconds=0;lastWidth=-1;active=-1;InvalidateVisual();
  }
  // Pause does not call SetPosition, preserving the active line.
  public void SetPosition(double realSeconds){
   seconds=Math.Max(0,realSeconds);
   int next=CurrentLine();
   if(next!=active){active=next;InvalidateVisual();}
  }
  int CurrentLine(){
   if(!HasExactTiming){if(duration<=0||starts.Count==0)return -1;return Math.Min(starts.Count-1,Math.Max(0,(int)Math.Floor(seconds/duration*starts.Count)));}
   int word=TranscriptTiming.ActiveWord(cues,seconds);
   return word<0?-1:TranscriptTiming.LineForOffset(starts,cues[word].Start);
  }
  FormattedText Format(string s){
   return new FormattedText(s,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
       new Typeface(UI.Font,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),FontSize,UI.Ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
  }
  static bool ClosePunc(char c){return "，。！？；：、）】》」』”’…,.!?;:)]}".IndexOf(c)>=0;}
  static bool OpenPunc(char c){return "（【《「『“‘([{".IndexOf(c)>=0;}
  static bool Latin(char c){return c<128&&char.IsLetterOrDigit(c);}
  void Reflow(double width){
   starts.Clear();rows.Clear();lastWidth=width;double max=Math.Max(12,width-2*Padding);
   int[] g=StringInfo.ParseCombiningCharacters(text);int a=0;
   while(a<g.Length){
    int i=a,fit=a,preferred=-1;
    while(i<g.Length){
     int from=g[a],to=i+1<g.Length?g[i+1]:text.Length;
     if(text[g[i]]=='\n'||text[g[i]]=='\r'){fit=i;break;}
     var tr=Format(text.Substring(from,to-from));
     if(tr.WidthIncludingTrailingWhitespace>max&&i>a){fit=i;break;}
     fit=++i;
     if(i<g.Length){
      char prev=text[g[i-1]],next=text[g[i]];
      if(!OpenPunc(prev)&&!ClosePunc(next)&&!(Latin(prev)&&Latin(next)))preferred=i;
     }
    }
    if(fit==a&&text[g[a]]!='\r'&&text[g[a]]!='\n')fit=a+1;
    if(i<g.Length&&fit>a&&text[g[i]]!='\r'&&text[g[i]]!='\n'&&preferred>a)fit=preferred;
    int end=fit<g.Length?g[fit]:text.Length;
    int start=g[a];
    if(end>start){starts.Add(start);rows.Add(Format(text.Substring(start,end-start)));}
    a=fit;
    while(a<g.Length&&(text[g[a]]=='\r'||text[g[a]]=='\n'))a++;
   }
   active=CurrentLine();
  }
  protected override void OnRender(DrawingContext dc){
   base.OnRender(dc);double w=ActualWidth,h=ActualHeight;
   if(w<1||h<1)return;if(Math.Abs(w-lastWidth)>.5)Reflow(w);
   if(rows.Count==0)return;
   // For clips with incompatible text/timing show a plain centered excerpt,
   // never falsely mark approximate timing as the spoken line.
   int center=active>=0?active:0;
   var bounds=new Rect(0,0,w,h);dc.PushClip(new RectangleGeometry(bounds));
   for(int i=Math.Max(0,center-(int)(h/Pitch)-1);i<Math.Min(rows.Count,center+(int)(h/Pitch)+2);i++){
    var row=rows[i];double centerY=Math.Max(row.Height/2+1,h/2-10);double y=centerY+(i-center)*Pitch-row.Height/2;
    var x=Math.Max(Padding,(w-row.Width)/2);
    if(markerEnabled&&HasExactTiming&&i==active){double left=Math.Max(1,x-3),right=Math.Min(w-1,x+row.Width+3);
     dc.DrawRoundedRectangle(marker,null,new Rect(left,y+2,Math.Max(0,right-left),Math.Max(1,row.Height-2)),3,3);}
    dc.DrawText(row,new Point(x,y));
   }
   dc.Pop();
  }
 }
}
