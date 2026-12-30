using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Automation;
using Microsoft.Win32;

namespace ListenDesk{
 static class DesktopProgram{
  [STAThread]public static void Main(string[] args){
   if(AutoUpdate.TryHandle(args))return;AutoUpdate.Start();var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};try{var w=new ModernWindow(args);app.Run(w);}catch(Exception e){MessageBox.Show("听页无法启动："+e.Message,"听页",MessageBoxButton.OK,MessageBoxImage.Error);}finally{AutoUpdate.AfterExit();}
  }
 }
 public sealed class ModernWindow:Window{
  internal enum PlaybackState{Idle,Loading,Playing,Paused,Finished}
  readonly Preferences pref;readonly bool persistPrefs;List<SpeechWord> mediaWords;
  readonly bool hadReadingLibraryBeforeLaunch;readonly ReadingLibrary readingLibrary;ReadingEntry activeReading;DispatcherTimer readingTimer;
  StackPanel recentPanel;LibraryWindow libraryWindow;internal Button LibraryButton;
  internal int ReadingIndex{get{return index;}}
  internal double ReadingOffset{get{return CurrentReadingOffset();}}
  internal string ReadingContent{get{return content;}}
  internal bool ReadingIsPlaying{get{return state==PlaybackState.Playing||state==PlaybackState.Loading;}}
  internal ReadingEntry ActiveReading{get{return activeReading;}}
  double CurrentReadingOffset(){
   if(mediaLoaded&&media!=null&&segments.Count>0){double duration;if(clipDurations.TryGetValue(ClipKey(index,SynthesisRate),out duration))return Math.Max(0,duration*media.PlayedFraction);return Math.Max(0,media.PositionSeconds*Math.Max(.5,Math.Min(1.5,1+generatedRate/10.0)));}
   return Math.Max(0,seekOffsetNatural);
  }
  void PersistReading(){
   if(readingLibrary==null||activeReading==null||segments.Count==0||importing||editing)return;
   try{readingLibrary.Progress(activeReading,index,segments.Count,CurrentReadingOffset(),pref.Voice.Id,state==PlaybackState.Finished);}
   catch(Exception e){System.Diagnostics.Debug.WriteLine(e);if(string.IsNullOrEmpty(error)){error="无法保存阅读记录，请检查本机存储空间及权限。";}}
  }
  void RefreshRecent(){
   if(recentPanel==null)return;recentPanel.Children.Clear();if(readingLibrary==null)return;
   if(activeReading!=null&&!string.Equals(sourcePath,activeReading.Path,StringComparison.Ordinal)){sourcePath=activeReading.Path;filename=Path.GetFileName(sourcePath);Refresh();}
   var rows=readingLibrary.List().OrderByDescending(x=>x.LastOpened).Take(3).ToList();if(rows.Count==0)return;
   var label=UI.Text("最近阅读",14,UI.Ink,true);label.Margin=new Thickness(0,18,0,8);recentPanel.Children.Add(label);
   foreach(var item in rows){
    var record=item;var row=UI.Btn("",false,42);row.Margin=new Thickness(0,0,0,7);row.HorizontalContentAlignment=HorizontalAlignment.Stretch;
    var inner=UI.Grid(UI.Star,UI.Auto);var txt=UI.Text(Path.GetFileName(record.Path),13,UI.Ink,true);txt.TextWrapping=TextWrapping.NoWrap;txt.TextTrimming=TextTrimming.CharacterEllipsis;UI.Put(inner,txt,0,0);
    var more=UI.Text(LibraryWindow.Details(record),11,UI.Muted);more.Margin=new Thickness(8,0,0,0);more.TextWrapping=TextWrapping.NoWrap;UI.Put(inner,more,0,1);row.Content=inner;row.ToolTip=record.Path;
    AutomationProperties.SetName(row,"继续阅读 "+Path.GetFileName(record.Path));row.Click+=async(s,e)=>await OpenReading(record);recentPanel.Children.Add(row);
   }
  }
  void OpenLibrary(){
   if(readingLibrary==null||importing||editing)return;if(libraryWindow!=null){libraryWindow.Activate();return;}
   PersistReading();var dialog=new LibraryWindow(this,readingLibrary,OpenReading,e=>{if(activeReading!=null&&activeReading.Id==e.Id)activeReading=null;},RefreshRecent);
   libraryWindow=dialog;dialog.Closed+=(s,e)=>libraryWindow=null;dialog.ShowDialog();RefreshRecent();
  }
  void ActivateReading(ReadingEntry entry,string path,string text,string mode){
   editing=false;filename=Path.GetFileName(path);sourcePath=path;method=mode??"";content=text;activeReading=entry;index=entry==null?0:entry.Segment;seekOffsetNatural=0;state=PlaybackState.Idle;BuildDocument();
   if(entry!=null){seekOffsetNatural=entry.VoiceId==pref.Voice.Id?Math.Max(0,entry.Offset):0;if(entry.Finished)state=PlaybackState.Finished;try{readingLibrary.Touch(entry);}catch{}}
   RefreshRecent();
  }
  internal async Task OpenReading(ReadingEntry entry){
   if(readingLibrary==null||entry==null||importing||closing||editing)return;PersistReading();double oldOffset=CurrentReadingOffset();CancelPreview();StopHere();importing=true;error="";Refresh();bool loaded=false;
   try{var text=await Task.Run(()=>readingLibrary.ReadText(entry));if(closing)return;ActivateReading(entry,entry.Path,text,entry.Method);loaded=true;}
   catch(Exception e){System.Diagnostics.Debug.WriteLine(e);seekOffsetNatural=oldOffset;error="无法打开保存的文字，请重新导入原文件。";}
   finally{importing=false;if(!closing){if(loaded){PersistReading();PrimeOffline();}Refresh();}}
  }
  public string[] OcrLanguages{get;private set;}
  readonly List<Run> runs=new List<Run>();List<Segment> segments=new List<Segment>();
  string content="",filename="未导入文件",sourcePath="",method="",error="";int index,highlight=-1,generation;
  bool importing,editing,updating,closing,seekDragging,mediaLoaded;
  PlaybackState state=PlaybackState.Idle;
  CancellationTokenSource session;sealed class AudioClip{public Task<byte[]> Task;public List<SpeechWord> Words;public int Rate;public bool Obsolete,Cached;public string CacheKey,Prepared;public int Pause;}readonly Dictionary<int,AudioClip> buffer=new Dictionary<int,AudioClip>();int prefetchCursor,failedStreak,foregroundRetryIndex=-1,foregroundRetryCount;bool backgroundRefill,cacheSaturated,retryScheduled;DateTime prefetchNotBefore;readonly Dictionary<int,DateTime> retryDue=new Dictionary<int,DateTime>();bool initialBuffer;long gapStarted,initialStartedTicks;internal double LastBufferGapMs;
  // Completed PCM belongs to the current document, engine, voice, rate and segment.
  // Seeking cancels obsolete work, but keeps completed clips in a bounded in-memory LRU.
  sealed class CachedClip{public byte[] Bytes;public string DiskFile;public long Size,DiskSize;public List<SpeechWord> Words;public LinkedListNode<string> Node;}
  const long CompletedCacheLimit=96L*1024*1024;const long DiskCacheLimit=2L*1024*1024*1024;const long MinimumFreeDisk=2L*1024*1024*1024;long diskCacheBytes;bool lowDiskBlocked;
  readonly Dictionary<string,CachedClip> completed=new Dictionary<string,CachedClip>();readonly LinkedList<string> completedLru=new LinkedList<string>();long completedBytes;string cacheDirectory;int documentEpoch;int silentSegments;
  readonly Dictionary<string,double> clipDurations=new Dictionary<string,double>();double[] timelineStarts;int timelinePrefix;string timelineVoice="";bool timelineDirty=true;double seekOffsetNatural;string lastTimelineText="";
  double Speed{get{return Math.Max(.5,Math.Min(1.5,1+pref.Rate/10.0));}}
  void EnsureTimeline(){
   if(timelineStarts==null||timelineStarts.Length!=segments.Count+1||timelineVoice!=pref.Voice.Id){timelineStarts=new double[segments.Count+1];timelinePrefix=0;timelineVoice=pref.Voice.Id;timelineDirty=true;}
   if(!timelineDirty)return;timelineDirty=false;
   while(timelinePrefix<segments.Count){double duration;if(!clipDurations.TryGetValue(ClipKey(timelinePrefix,SynthesisRate),out duration)){if(Prepared(segments[timelinePrefix].Text).Length!=0)break;duration=0;}
    timelineStarts[timelinePrefix+1]=timelineStarts[timelinePrefix]+Math.Max(0,duration);timelinePrefix++;}
  }
  internal int SegmentCount{get{return segments.Count;}}
  internal bool TimelineComplete{get{EnsureTimeline();return segments.Count>0&&timelinePrefix==segments.Count;}}
  internal double TimelineSeconds{get{EnsureTimeline();return timelineStarts[timelinePrefix]/Speed;}}
  internal double TimelinePosition{
   get{EnsureTimeline();if(segments.Count==0)return 0;if(state==PlaybackState.Finished&&TimelineComplete)return TimelineSeconds;if(index>timelinePrefix)return -1;
    double source=timelineStarts[index];double duration;clipDurations.TryGetValue(ClipKey(index,SynthesisRate),out duration);
    if(mediaLoaded&&media!=null)source+=duration*media.PlayedFraction;else source+=Math.Min(duration,seekOffsetNatural);
    return source/Speed;}
  }
  static string TimeText(double seconds){if(seconds<0||double.IsNaN(seconds)||double.IsInfinity(seconds))return "--:--";long n=(long)Math.Floor(Math.Max(0,seconds)+.01);return n>=3600?(n/3600).ToString("00")+":"+((n%3600)/60).ToString("00")+":"+(n%60).ToString("00"):(n/60).ToString("00")+":"+(n%60).ToString("00");}
  string TimelineText(double position){return TimeText(position)+" / "+(TimelineComplete?TimeText(TimelineSeconds):"--:--");}
  internal string ProgressDisplay{get{return pref.TimeMode?TimelineText(TimelinePosition):segments.Count==0?"0 / 0":(index+1)+" / "+segments.Count;}}
  internal void ToggleProgressMode(){seekDragging=false;pref.TimeMode=!pref.TimeMode;SavePrefs();lastTimelineText="";UpdateProgressControls();Refresh(); }
  void UpdateProgressControls(){if(PrevButton==null||NextButton==null||ModeSwitchButton==null)return;UI.SetText(PrevButton,pref.TimeMode?"−10 秒":"上一段");UI.SetText(NextButton,pref.TimeMode?"+10 秒":"下一段");PrevButton.ToolTip=pref.TimeMode?"后退 10 秒":"上一段";NextButton.ToolTip=pref.TimeMode?"快进 10 秒":"下一段";UI.SetText(ModeSwitchButton,pref.TimeMode?"时间 ↔":"段落 ↔");ModeSwitchButton.ToolTip=pref.TimeMode?"切换为段落进度":"切换为时间进度";AutomationProperties.SetName(ModeSwitchButton,ModeSwitchButton.ToolTip.ToString());Seek.LargeChange=pref.TimeMode?10:1;}
  void RefreshTimeline(){
   if(Seek==null||ProgressLabel==null||PrevButton==null||NextButton==null||closing)return;EnsureTimeline();bool can=!importing&&!editing&&segments.Count>0;string display;
   if(pref.TimeMode){double seconds=TimelinePosition,available=TimelineSeconds;can=can&&available>0;
    if(!seekDragging){bool before=updating;updating=true;Seek.Maximum=available>0?available:1;Seek.Value=Math.Max(0,Math.Min(available,seconds));updating=before;}
    Seek.IsEnabled=can;Seek.ToolTip=TimelineComplete?"拖动至播放时间":"可拖动已生成的部分，总时长计算中";display=TimelineText(seekDragging?Seek.Value:seconds);PrevButton.IsEnabled=can&&seconds>.15;NextButton.IsEnabled=can&&seconds>=0&&seconds<available-.15;
   }else{if(!seekDragging){bool before=updating;updating=true;Seek.Maximum=Math.Max(1,segments.Count-1);Seek.Value=Math.Min(index,Seek.Maximum);updating=before;}
    Seek.IsEnabled=can&&segments.Count>1;Seek.ToolTip="拖动至朗读段落";display=segments.Count==0?"0 / 0":(seekDragging?(int)Math.Round(Seek.Value)+1:index+1)+" / "+segments.Count;PrevButton.IsEnabled=can&&index>0;NextButton.IsEnabled=can&&index<segments.Count-1;
   }
   if(display!=lastTimelineText){ProgressLabel.Text=display;lastTimelineText=display;}
   if(floating!=null)floating.SetPlaybackTime(display,PrevButton.IsEnabled,NextButton.IsEnabled,pref.TimeMode);
  }
  void SeekFromSlider(double value){if(pref.TimeMode)SeekSeconds(value);else Jump((int)Math.Round(value),state==PlaybackState.Playing||state==PlaybackState.Loading);}
  void Navigate(int direction){if(pref.TimeMode)SkipSeconds(direction*10);else Jump(index+direction,state==PlaybackState.Playing||state==PlaybackState.Loading);}

  internal void SeekSeconds(double seconds){
   if(importing||editing||segments.Count==0||closing)return;EnsureTimeline();if(timelinePrefix==0||TimelineSeconds<=0)return;
   bool resume=state==PlaybackState.Playing||state==PlaybackState.Loading,paused=state==PlaybackState.Paused;
   double natural=Math.Max(0,Math.Min(timelineStarts[timelinePrefix],seconds*Speed));int lo=0,hi=timelinePrefix;
   while(lo+1<hi){int mid=(lo+hi)/2;if(timelineStarts[mid]<=natural)lo=mid;else hi=mid;}
   int target=lo;while(target<timelinePrefix-1&&timelineStarts[target+1]<=natural)target++;
   double offset=Math.Max(0,natural-timelineStarts[target]);if(offset>=timelineStarts[target+1]-timelineStarts[target])offset=Math.Max(0,timelineStarts[target+1]-timelineStarts[target]-.001);
   CancelSession();index=target;seekOffsetNatural=offset;state=PlaybackState.Idle;PersistReading();Highlight(true);if(floating!=null)floating.ResetReadingScroll();if(resume||paused)Begin(true,paused);else{PrimeOffline();Refresh();}
  }
  void SkipSeconds(double delta){double position=TimelinePosition;if(position>=0)SeekSeconds(Math.Max(0,position+delta));}

  internal byte[] ActualQaCurrentPcm(){return Recall(ClipKey(index,pref.Rate));}
  internal List<SpeechWord> ActualQaCurrentWords(){return mediaWords;}
  internal string ActualQaPrepared(){return Prepared(CurrentText);}
  internal string Prepared(string value){return SpeechText.PrepareEdge(value,pref.Voice.Locale);}
  internal bool LastPlaybackWasCached;internal int CompletedClipCount{get{return completed.Count;}}
  bool CacheAtNaturalRate{get{return true;}}
  int SynthesisRate{get{return 0;}}
  string ClipKey(int i,int rate){return documentEpoch+"|edge:"+pref.Voice.Id+"|0|"+i;}
  bool HasCached(string key){return completed.ContainsKey(key);}
  byte[] Recall(string key){CachedClip c;if(!completed.TryGetValue(key,out c))return null;completedLru.Remove(c.Node);completedLru.AddLast(c.Node);if(c.Bytes!=null)return c.Bytes;try{using(var file=File.OpenRead(c.DiskFile))using(var gzip=new GZipStream(file,CompressionMode.Decompress))using(var output=new MemoryStream((int)c.Size)){gzip.CopyTo(output);var data=output.ToArray();if(data.LongLength!=c.Size)throw new InvalidDataException("Incomplete cache");return data;}}catch{completed.Remove(key);completedLru.Remove(c.Node);diskCacheBytes=Math.Max(0,diskCacheBytes-c.DiskSize);try{File.Delete(c.DiskFile);}catch{}return null;}}
  bool Spill(CachedClip c){string path=null;try{if(c.Bytes==null)return true;string temp=Path.GetTempPath();var drive=new DriveInfo(Path.GetPathRoot(temp));if(diskCacheBytes>=DiskCacheLimit)return false;if(drive.AvailableFreeSpace<c.Size+MinimumFreeDisk){lowDiskBlocked=true;return false;}if(cacheDirectory==null){cacheDirectory=Path.Combine(temp,"ListenDesk-session-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(cacheDirectory);}path=Path.Combine(cacheDirectory,Guid.NewGuid().ToString("N")+".wav.gz");using(var file=File.Create(path))using(var gzip=new GZipStream(file,CompressionLevel.Fastest)){gzip.Write(c.Bytes,0,c.Bytes.Length);}long size=new FileInfo(path).Length;if(diskCacheBytes+size>DiskCacheLimit){File.Delete(path);return false;}c.DiskFile=path;c.DiskSize=size;diskCacheBytes+=size;completedBytes-=c.Size;c.Bytes=null;return true;}catch{if(path!=null)try{File.Delete(path);}catch{}return false;}}
  void Remember(string key,byte[] data,List<SpeechWord> words){
   if(data==null||data.Length<44)return;
   CachedClip existing;if(completed.TryGetValue(key,out existing)){completedLru.Remove(existing.Node);completedLru.AddLast(existing.Node);return;}
   double duration=WaveTiming.DurationSeconds(data),oldDuration;int changedIndex;if(clipDurations.TryGetValue(key,out oldDuration)&&Math.Abs(oldDuration-duration)>.001&&timelineVoice==pref.Voice.Id&&int.TryParse(key.Substring(key.LastIndexOf('|')+1),out changedIndex)&&changedIndex<timelinePrefix)timelinePrefix=changedIndex;clipDurations[key]=duration;timelineDirty=true;if(data.LongLength>CompletedCacheLimit)return;
   while(completedBytes+data.LongLength>CompletedCacheLimit){var old=completedLru.First;while(old!=null&&completed[old.Value].Bytes==null)old=old.Next;if(old==null)break;var c=completed[old.Value];if(Spill(c))continue;cacheSaturated=true;completedBytes-=c.Size;completed.Remove(old.Value);completedLru.Remove(old);}
   completed[key]=new CachedClip{Bytes=data,Size=data.LongLength,Words=words,Node=completedLru.AddLast(key)};completedBytes+=data.LongLength;RefreshTimeline();
  }
  void ClearCompleted(){foreach(var c in completed.Values)if(c.DiskFile!=null)try{File.Delete(c.DiskFile);}catch{}completed.Clear();completedLru.Clear();clipDurations.Clear();timelineStarts=null;timelinePrefix=0;timelineDirty=true;lastTimelineText="";completedBytes=0;diskCacheBytes=0;cacheSaturated=false;lowDiskBlocked=false;if(cacheDirectory!=null){try{Directory.Delete(cacheDirectory,false);}catch{}cacheDirectory=null;}}

  readonly Dictionary<string,Task<byte[]>> tempoPrepared=new Dictionary<string,Task<byte[]>>();
  string TempoKey(string key,int rate){return key+"|tempo:"+rate;}
  Task<byte[]> TempoFor(string key,byte[] original,int rate){if(rate==0)return Task.FromResult(original);string k=TempoKey(key,rate);Task<byte[]> t;if(tempoPrepared.TryGetValue(k,out t))return t;double speed=Math.Max(.5,Math.Min(1.5,1+rate/10.0));t=Task.Run(()=>{double scale;return WaveTiming.StretchSpeech(original,speed,out scale);});tempoPrepared[k]=t;return t;}
  void PrepareTempo(){if(!CacheAtNaturalRate||pref.Rate==0||closing)return;var allowed=new HashSet<string>();for(int i=index;i<Math.Min(segments.Count,index+5);i++){string key=ClipKey(i,SynthesisRate),tk=TempoKey(key,pref.Rate);allowed.Add(tk);if(tempoPrepared.ContainsKey(tk))continue;var data=Recall(key);if(data!=null)TempoFor(key,data,pref.Rate);}foreach(string key in tempoPrepared.Keys.Where(k=>!allowed.Contains(k)).ToArray())tempoPrepared.Remove(key);}
  PcmPlayer media,previewPlayer;CancellationTokenSource previewCts;int previewTicket;bool previewActive;string previewText="",previewError="";int generatedRate;
  FloatWindow floating;SettingsWindow settings;UpdateToastWindow updateToast;bool updateToastShown;
  internal Grid RootGrid;internal TextBlock DocumentTitle,DocumentInfo,StatusLabel,ProgressLabel,ErrorLabel,ModeLabel,CacheLabel,UpdateLabel;
  internal Button ImportButton,FloatButton,SettingsButton,PrevButton,PlayButton,NextButton,StopButton,EditButton,OcrButton,EmptyImport,ModeSwitchButton;
  internal RichTextBox Reader;internal TextBox Editor;internal Slider Seek,RateSlider,VolumeSlider;internal TextBlock RateLabel,VolumeLabel;Border errorBox;Grid emptyView;
  public ModernWindow(string[] args):this(args,null){}
  internal ModernWindow(string[] args,Preferences overridePref):this(args,overridePref,null){}
  internal ModernWindow(string[] args,Preferences overridePref,ReadingLibrary libraryOverride){
   persistPrefs=overridePref==null;pref=overridePref??Preferences.Load();
   hadReadingLibraryBeforeLaunch=persistPrefs&&Directory.Exists(ReadingLibrary.DefaultDirectory);
   readingLibrary=libraryOverride; if(readingLibrary==null&&persistPrefs)try{readingLibrary=new ReadingLibrary(ReadingLibrary.DefaultDirectory);}catch(Exception e){System.Diagnostics.Debug.WriteLine(e);}
   try{OcrLanguages=DocumentReader.OcrLanguages();}catch{OcrLanguages=new string[0];}
   if(!OcrLanguages.Contains(pref.OcrLanguage))pref.OcrLanguage=OcrLanguages.Contains("zh-Hans-CN")?"zh-Hans-CN":(OcrLanguages.FirstOrDefault()??"");
   UI.WindowDefaults(this);Title="听页";WindowStartupLocation=WindowStartupLocation.CenterScreen;ResizeMode=ResizeMode.CanResize;AllowDrop=true;
   Rect work=SystemParameters.WorkArea;Width=Math.Min(1110,work.Width-20);Height=Math.Min(696,work.Height-20);MinWidth=Math.Min(600,work.Width-16);MinHeight=Math.Min(445,work.Height-16);
   Build();RefreshRecent();if(readingLibrary!=null){readingTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(4)};readingTimer.Tick+=(s,e)=>PersistReading();readingTimer.Start();}
   if(persistPrefs){AutoUpdate.StatusChanged+=UpdateStatus;UpdateStatus(AutoUpdate.Status);}UI.AddCaption(this);Refresh();SizeChanged+=(s,e)=>AdjustLayout();Loaded+=(s,e)=>AdjustLayout();
   PreviewDragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
   Drop+=async(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){var p=(string[])e.Data.GetData(DataFormats.FileDrop);if(p.Length>0)await LoadFile(p[0],false);}};
   PreviewKeyDown+=(s,e)=>{if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.O){e.Handled=true;Choose();}else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.Space){e.Handled=true;Toggle();}};
   Loaded+=async(s,e)=>{var warm=EdgeSpeech.WarmAsync();if(persistPrefs)ShowUpdateNotice();if(args.Length>0&&File.Exists(args[0]))await LoadFile(args[0],false);};
   Closing+=(s,e)=>{PersistReading();if(readingTimer!=null)readingTimer.Stop();closing=true;if(libraryWindow!=null)libraryWindow.Close();AutoUpdate.StatusChanged-=UpdateStatus;if(updateToast!=null)updateToast.Close();SavePrefs();CancelPreview();CancelSession();if(floating!=null)floating.Close();if(settings!=null)settings.Close();ClearCompleted();};
  }
  void ShowUpdateNotice(){
   var notes=AutoUpdate.TakeNotice();if(notes==null||notes.Length==0||AutoUpdate.SuppressMergedNotice(hadReadingLibraryBeforeLaunch))return;
   var dialog=new Window{Title="更新公告",Owner=this,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,SizeToContent=SizeToContent.Height,Width=390,ResizeMode=ResizeMode.NoResize};UI.WindowDefaults(dialog);dialog.MaxHeight=SystemParameters.WorkArea.Height-20;
   var box=new StackPanel{Margin=new Thickness(23,18,23,18)};dialog.Content=box;var title=UI.Text("更新公告",20,UI.Ink,true);box.Children.Add(title);
   var version=UI.Text(AutoUpdate.VersionText,12,UI.Muted);version.Margin=new Thickness(0,3,0,12);box.Children.Add(version);
   foreach(string note in notes){var item=UI.Text("•  "+note,13,UI.Ink);item.TextWrapping=TextWrapping.Wrap;item.Margin=new Thickness(0,0,0,7);box.Children.Add(item);}
   var ok=UI.Btn("知道了",true,36);ok.MinWidth=100;ok.HorizontalAlignment=HorizontalAlignment.Right;ok.Margin=new Thickness(0,12,0,0);ok.Click+=(sender,e)=>dialog.Close();box.Children.Add(ok);dialog.ShowDialog();
  }
  void UpdateStatus(string value){if(closing)return;Dispatcher.BeginInvoke(new Action(()=>{if(closing||UpdateLabel==null)return;UpdateLabel.Text=value;UpdateLabel.Visibility=value.StartsWith("正在下载")||value.StartsWith("退出时")||value.StartsWith("已更新")?Visibility.Visible:Visibility.Collapsed;UpdateLabel.ToolTip="ListenDesk "+AutoUpdate.VersionText+" · "+value;if(settings!=null)settings.UpdateStatus(value);if(IsReadyToast(value)&&!updateToastShown){updateToastShown=true;try{updateToast=new UpdateToastWindow(this,floating);updateToast.Closed+=(s,e)=>updateToast=null;updateToast.Show();}catch(Exception e){System.Diagnostics.Debug.WriteLine(e);}}}));}
  internal static bool IsReadyToast(string value){return value!=null&&value.StartsWith("退出时自动更新",StringComparison.Ordinal);}
  void SavePrefs(){if(persistPrefs)pref.Save();}
  Grid headerPanel,pageHeaderPanel,textPanel,bottomPanel,transportPanel,adjustmentPanel;Border footerPanel;
  void AdjustLayout(){if(headerPanel==null)return;bool compact=ActualHeight<475;if(ModeLabel!=null)ModeLabel.Visibility=ActualWidth>=760?Visibility.Visible:Visibility.Collapsed;RootGrid.Margin=new Thickness(compact?8:14);headerPanel.Margin=new Thickness(0,0,0,compact?6:10);pageHeaderPanel.Margin=compact?new Thickness(13,6,13,6):new Thickness(23,16,23,12);DocumentTitle.FontSize=compact?18:22;DocumentInfo.Visibility=compact?Visibility.Collapsed:Visibility.Visible;DocumentTitle.ToolTip=filename+" · "+method+" · "+content.Length+" 字符";textPanel.Margin=compact?new Thickness(11,5,11,5):new Thickness(20,13,20,10);Reader.Padding=compact?new Thickness(5,2,6,2):new Thickness(8,4,12,8);bottomPanel.Margin=compact?new Thickness(8,4,8,4):new Thickness(12,9,12,10);transportPanel.Margin=new Thickness(0,compact?3:8,0,0);adjustmentPanel.Margin=new Thickness(0,compact?2:8,0,0);footerPanel.Margin=new Thickness(0,compact?6:10,0,0);foreach(var b in new[]{ImportButton,FloatButton,SettingsButton,LibraryButton,PrevButton,PlayButton,NextButton,StopButton}){b.Height=compact?32:38;b.MinHeight=b.Height;b.Padding=compact?new Thickness(10,4,10,4):new Thickness(13,8,13,8);}foreach(var b in new[]{EditButton,OcrButton}){b.Height=compact?30:34;b.MinHeight=b.Height;b.Padding=compact?new Thickness(10,4,10,4):new Thickness(13,7,13,7);}}
  void Build(){
   RootGrid=UI.Grid(UI.Star);RootGrid.Margin=new Thickness(14);UI.Row(RootGrid,UI.Auto);UI.Row(RootGrid,UI.Star);UI.Row(RootGrid,UI.Auto);Content=RootGrid;
   var header=UI.Grid(UI.Star,UI.Auto,UI.Auto,UI.Auto,UI.Auto);headerPanel=header;header.Margin=new Thickness(0,0,0,10);
   var brand=UI.Grid(UI.Auto,UI.Star);UI.Put(brand,UI.Logo(34),0,0);var brandText=UI.Text("听页",20,UI.Ink,true);brandText.Margin=new Thickness(9,0,3,0);brandText.TextWrapping=TextWrapping.NoWrap;var brandStack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};brandStack.Children.Add(brandText);UpdateLabel=UI.Text("",10,UI.Muted);UpdateLabel.Margin=new Thickness(9,0,3,0);UpdateLabel.TextTrimming=TextTrimming.CharacterEllipsis;UpdateLabel.TextWrapping=TextWrapping.NoWrap;UpdateLabel.Visibility=Visibility.Collapsed;brandStack.Children.Add(UpdateLabel);UI.Put(brand,brandStack,0,1);UI.Put(header,brand,0,0);
   ImportButton=UI.Btn("导入文件",true,38);ImportButton.ToolTip="导入后将正文发送至微软语音服务并缓存音频。";ImportButton.MinWidth=91;ImportButton.Margin=new Thickness(5,0,0,0);ImportButton.Click+=(s,e)=>Choose();UI.Put(header,ImportButton,0,1);
   FloatButton=UI.Btn("悬浮窗",false,38);FloatButton.MinWidth=83;FloatButton.Margin=new Thickness(7,0,0,0);FloatButton.Click+=(s,e)=>ToggleFloat();UI.Put(header,FloatButton,0,2);
   SettingsButton=UI.Btn("朗读设置",false,38);SettingsButton.MinWidth=90;SettingsButton.Margin=new Thickness(7,0,0,0);SettingsButton.Click+=(s,e)=>OpenSettings();UI.Put(header,SettingsButton,0,3);
    LibraryButton=UI.Btn("文档",false,38);LibraryButton.MinWidth=64;LibraryButton.Margin=new Thickness(7,0,0,0);LibraryButton.Click+=(s,e)=>OpenLibrary();UI.Put(header,LibraryButton,0,4);
   RootGrid.Children.Add(header);Grid.SetRow(header,0);
   var page=UI.Grid(UI.Star);UI.Row(page,UI.Auto);UI.Row(page,UI.Auto);UI.Row(page,UI.Star);UI.Row(page,UI.Auto);
   var pageHead=UI.Grid(UI.Star,UI.Auto,UI.Auto);pageHeaderPanel=pageHead;pageHead.Margin=new Thickness(23,16,23,12);
   var docStack=new StackPanel{Orientation=Orientation.Vertical};DocumentTitle=UI.Text("尚未导入文件",22,UI.Ink,true);DocumentTitle.TextWrapping=TextWrapping.NoWrap;DocumentTitle.TextTrimming=TextTrimming.CharacterEllipsis;DocumentInfo=UI.Text("EPUB · PSD · TXT · DOCX · 图片",12,UI.Muted);DocumentInfo.TextWrapping=TextWrapping.NoWrap;DocumentInfo.TextTrimming=TextTrimming.CharacterEllipsis;DocumentInfo.Margin=new Thickness(0,5,0,0);docStack.Children.Add(DocumentTitle);docStack.Children.Add(DocumentInfo);UI.Put(pageHead,docStack,0,0);
   OcrButton=UI.Btn("识别图像",false,34);OcrButton.Margin=new Thickness(8,0,0,0);OcrButton.Click+=async(s,e)=>{if(sourcePath.EndsWith(".psd",StringComparison.OrdinalIgnoreCase))await LoadFile(sourcePath,true);};UI.Put(pageHead,OcrButton,0,1);
   EditButton=UI.Btn("校对文字",false,34);EditButton.Margin=new Thickness(8,0,0,0);EditButton.Click+=(s,e)=>ToggleEdit();UI.Put(pageHead,EditButton,0,2);
   UI.Put(page,pageHead,0,0);UI.Put(page,UI.Divider(),1,0);
   var textArea=UI.Grid(UI.Star);textPanel=textArea;textArea.Margin=new Thickness(20,13,20,10);UI.Put(page,textArea,2,0);
   Reader=new RichTextBox{IsReadOnly=true,IsDocumentEnabled=false,BorderThickness=new Thickness(0),Background=UI.Paper,Foreground=UI.Ink,FontFamily=UI.Font,FontSize=17.5,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(8,4,12,8),AcceptsTab=false,IsUndoEnabled=false};
   Reader.Document=new FlowDocument{PagePadding=new Thickness(0),FontFamily=UI.Font,FontSize=17.5,Foreground=UI.Ink};AutomationProperties.SetName(Reader,"原文阅读区");Reader.MouseDoubleClick+=(s,e)=>{if(editing||segments.Count==0)return;TextPointer pos=Reader.GetPositionFromPoint(e.GetPosition(Reader),true);if(pos==null)return;int i=FindRun(pos);if(i>=0)Jump(i,state==PlaybackState.Playing||state==PlaybackState.Loading);};UI.Put(textArea,Reader,0,0);
   Editor=new TextBox{Visibility=Visibility.Collapsed,AcceptsReturn=true,AcceptsTab=true,TextWrapping=TextWrapping.Wrap,FontFamily=UI.Font,FontSize=17,Foreground=UI.Ink,BorderThickness=new Thickness(0),Padding=new Thickness(8),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=UI.Paper};AutomationProperties.SetName(Editor,"校对文字");UI.Put(textArea,Editor,0,0);
   emptyView=UI.Grid(UI.Star);var emptyBody=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,MaxWidth=360};var logo=UI.Logo(48);logo.HorizontalAlignment=HorizontalAlignment.Center;emptyBody.Children.Add(logo);var h=UI.Text("导入你想听的文件",19,UI.Ink,true);h.TextAlignment=TextAlignment.Center;h.Margin=new Thickness(0,10,0,4);emptyBody.Children.Add(h);var hint=UI.Text("也可以将文件直接拖到窗口\n正文将发送至微软语音服务",13,UI.Muted);hint.TextAlignment=TextAlignment.Center;hint.Margin=new Thickness(0,0,0,13);emptyBody.Children.Add(hint);EmptyImport=UI.Btn("选择文件",true,38);EmptyImport.MinWidth=120;EmptyImport.HorizontalAlignment=HorizontalAlignment.Center;EmptyImport.Click+=(s,e)=>Choose();emptyBody.Children.Add(EmptyImport);recentPanel=new StackPanel{Width=340,MaxWidth=360};emptyBody.Children.Add(recentPanel);emptyView.Children.Add(new ScrollViewer{Content=emptyBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});UI.Put(textArea,emptyView,0,0);
   errorBox=new Border{Background=UI.ErrorBg,CornerRadius=new CornerRadius(7),Padding=new Thickness(10,7,10,7),Margin=new Thickness(23,0,23,10),Visibility=Visibility.Collapsed};ErrorLabel=UI.Text("",12,UI.Danger);errorBox.Child=new ScrollViewer{Content=ErrorLabel,MaxHeight=48,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};UI.Put(page,errorBox,3,0);
   var pageCard=UI.Card(page);UI.Put(RootGrid,pageCard,1,0);
   var bottom=UI.Grid(UI.Star);bottomPanel=bottom;bottom.Margin=new Thickness(12,9,12,10);UI.Row(bottom,UI.Auto);UI.Row(bottom,UI.Auto);UI.Row(bottom,UI.Auto);
   var progress=UI.Grid(UI.Auto,UI.Star,UI.Auto);StatusLabel=UI.Text("等待导入",12,UI.Accent,true);StatusLabel.Margin=new Thickness(0,0,10,0);StatusLabel.MinWidth=59;StatusLabel.TextWrapping=TextWrapping.NoWrap;StatusLabel.TextTrimming=TextTrimming.CharacterEllipsis;UI.Put(progress,StatusLabel,0,0);
   Seek=UI.Slider(0,1,0,"播放时间");Seek.Margin=new Thickness(2,0,2,0);Seek.TickFrequency=1;Seek.SmallChange=1;Seek.LargeChange=10;Seek.ValueChanged+=(s,e)=>{if(updating||segments.Count==0)return;if(seekDragging){RefreshTimeline();return;}SeekFromSlider(e.NewValue);};Seek.PreviewMouseLeftButtonDown+=(s,e)=>seekDragging=true;Seek.PreviewMouseLeftButtonUp+=(s,e)=>{if(seekDragging){seekDragging=false;SeekFromSlider(Seek.Value);}};Seek.LostMouseCapture+=(s,e)=>{if(seekDragging){seekDragging=false;SeekFromSlider(Seek.Value);}};UI.Put(progress,Seek,0,1);
   ProgressLabel=UI.Text("0 / 0",12,UI.Ink,true);ProgressLabel.TextWrapping=TextWrapping.NoWrap;ProgressLabel.Margin=new Thickness(10,0,0,0);UI.Put(progress,ProgressLabel,0,2);UI.Put(bottom,progress,0,0);
   var transport=UI.Grid(UI.Star,UI.Auto,UI.Star);transportPanel=transport;transport.Margin=new Thickness(0,8,0,0);
   ModeLabel=UI.Text("Edge 在线",10,UI.Muted,true);ModeLabel.TextWrapping=TextWrapping.NoWrap;ModeLabel.TextTrimming=TextTrimming.CharacterEllipsis;ModeLabel.Margin=new Thickness(6,0,0,0);var modeGroup=UI.Grid(UI.Auto,UI.Star);ModeSwitchButton=UI.Btn("段落 ↔",false,26);ModeSwitchButton.Width=66;ModeSwitchButton.FontSize=11;ModeSwitchButton.Padding=new Thickness(4,2,4,2);ModeSwitchButton.HorizontalAlignment=HorizontalAlignment.Left;ModeSwitchButton.Click+=(s,e)=>ToggleProgressMode();UI.Put(modeGroup,ModeSwitchButton,0,0);UI.Put(modeGroup,ModeLabel,0,1);UI.Put(transport,modeGroup,0,0);CacheLabel=UI.Text("",11,UI.Muted);CacheLabel.TextAlignment=TextAlignment.Right;CacheLabel.TextWrapping=TextWrapping.NoWrap;CacheLabel.TextTrimming=TextTrimming.CharacterEllipsis;UI.Put(transport,CacheLabel,0,2);
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};PrevButton=UI.Btn("−10 秒",false,38);PrevButton.ToolTip="后退 10 秒";AutomationProperties.SetName(PrevButton,"后退十秒");PrevButton.MinWidth=76;PrevButton.Margin=new Thickness(0,0,5,0);PlayButton=UI.Btn("开始朗读",true,38);PlayButton.MinWidth=117;PlayButton.Margin=new Thickness(0,0,5,0);NextButton=UI.Btn("+10 秒",false,38);NextButton.ToolTip="快进 10 秒";AutomationProperties.SetName(NextButton,"快进十秒");NextButton.MinWidth=76;NextButton.Margin=new Thickness(0,0,5,0);StopButton=UI.Btn("停止",false,38);StopButton.MinWidth=61;
   PrevButton.Click+=(s,e)=>Navigate(-1);PlayButton.Click+=(s,e)=>Toggle();NextButton.Click+=(s,e)=>Navigate(1);StopButton.Click+=(s,e)=>{StopHere();index=0;Highlight(true);Refresh();};buttons.Children.Add(PrevButton);buttons.Children.Add(PlayButton);buttons.Children.Add(NextButton);buttons.Children.Add(StopButton);UI.Put(transport,buttons,0,1);UI.Put(bottom,transport,1,0);
   var adjust=UI.Grid(UI.Star,UI.Star);adjustmentPanel=adjust;adjust.MaxWidth=510;adjust.HorizontalAlignment=HorizontalAlignment.Stretch;adjust.Margin=new Thickness(0,8,0,0);

   var rateGroup=UI.Grid(UI.Auto,UI.Star,UI.Px(38));rateGroup.Margin=new Thickness(0,0,11,0);var rateTitle=UI.Text("语速",12,UI.Muted,true);rateTitle.TextWrapping=TextWrapping.NoWrap;rateTitle.Margin=new Thickness(0,0,5,0);UI.Put(rateGroup,rateTitle,0,0);

   RateSlider=UI.Slider(-5,5,pref.Rate,"语速");RateSlider.ToolTip="语速调整将在接下来生效";RateSlider.ValueChanged+=(s,e)=>{if(!updating)SetRate((int)Math.Round(e.NewValue));};UI.Put(rateGroup,RateSlider,0,1);

   RateLabel=UI.Text(UI.RateText(pref.Rate),12,UI.Ink);RateLabel.TextWrapping=TextWrapping.NoWrap;RateLabel.TextAlignment=TextAlignment.Right;UI.Put(rateGroup,RateLabel,0,2);UI.Put(adjust,rateGroup,0,0);

   var volumeGroup=UI.Grid(UI.Auto,UI.Star,UI.Px(38));volumeGroup.Margin=new Thickness(11,0,0,0);var volumeTitle=UI.Text("音量",12,UI.Muted,true);volumeTitle.TextWrapping=TextWrapping.NoWrap;volumeTitle.Margin=new Thickness(0,0,5,0);UI.Put(volumeGroup,volumeTitle,0,0);

   VolumeSlider=UI.Slider(0,100,pref.Volume,"音量");VolumeSlider.TickFrequency=5;VolumeSlider.SmallChange=5;VolumeSlider.LargeChange=10;VolumeSlider.ValueChanged+=(s,e)=>{if(!updating)SetVolume((int)Math.Round(e.NewValue));};UI.Put(volumeGroup,VolumeSlider,0,1);

   VolumeLabel=UI.Text(pref.Volume+"%",12,UI.Ink);VolumeLabel.TextWrapping=TextWrapping.NoWrap;VolumeLabel.TextAlignment=TextAlignment.Right;UI.Put(volumeGroup,VolumeLabel,0,2);UI.Put(adjust,volumeGroup,0,1);UI.Put(bottom,adjust,2,0);

   var bottomCard=UI.Card(bottom);footerPanel=bottomCard;bottomCard.Margin=new Thickness(0,10,0,0);UI.Put(RootGrid,bottomCard,2,0);UpdateProgressControls();
  }
  void Choose(){
   if(importing||editing)return;var f=new OpenFileDialog{Title="导入朗读文件",CheckFileExists=true,RestoreDirectory=true,Filter="支持的文件|*.epub;*.psd;*.txt;*.md;*.docx;*.png;*.jpg;*.jpeg;*.bmp|电子书|*.epub|Photoshop|*.psd|文本|*.txt;*.md|Word|*.docx|图片|*.png;*.jpg;*.jpeg;*.bmp"};
   if(f.ShowDialog(this)==true){var ignored=LoadFile(f.FileName,false);}
  }
  internal async Task LoadFile(string path,bool force){

   if(importing||closing)return;if(editing){error="请先完成文字校对，再导入其他文件。";Refresh();return;}PersistReading();double oldOffset=CurrentReadingOffset();CancelPreview();StopHere();bool loaded=false;importing=true;error="";Refresh();
    try{
     path=Path.GetFullPath(path);string lang=pref.OcrLanguage;FileFingerprint identity=null;ReadingEntry existing=null;
     if(readingLibrary!=null){
      identity=await Task.Run(()=>FileFingerprint.Read(path));if(closing)return;
      if(!force)existing=readingLibrary.Find(path,identity);
     }
     if(existing!=null){string cached=await Task.Run(()=>readingLibrary.ReadText(existing));if(closing)return;try{readingLibrary.Relink(existing,path,identity);}catch{}ActivateReading(existing,path,cached,existing.Method);loaded=true;}
     else{
      var data=await Task.Run(()=>DocumentReader.Read(path,lang,force));if(closing)return;
      if(string.IsNullOrWhiteSpace(data.Text)||!data.Text.Any(char.IsLetterOrDigit))throw new InvalidDataException("该文件没有可朗读的文字。");
      ReadingEntry entry=null;string saveError="";
      if(readingLibrary!=null&&identity!=null){try{var check=new FileInfo(path);if(check.Length!=identity.Length||check.LastWriteTimeUtc.Ticks!=identity.Ticks)throw new IOException();entry=readingLibrary.Add(path,identity,data.Text,data.Method);}catch(Exception e){System.Diagnostics.Debug.WriteLine(e);saveError="本次文字已导入，但无法保存阅读记录。";}}
      ActivateReading(entry,path,data.Text,data.Method);error=saveError;loaded=true;
     }
    }catch(Exception e){System.Diagnostics.Debug.WriteLine(e);seekOffsetNatural=oldOffset;error=ImportError(e);}finally{importing=false;if(!closing){if(loaded){PersistReading();PrimeOffline();}Refresh();}}
  }
  static string ImportError(Exception e){if(e is UnauthorizedAccessException)return "没有读取此文件的权限。";if(e is FileNotFoundException||e is DirectoryNotFoundException)return "文件不存在或已移动。";if(e is System.Text.DecoderFallbackException)return "无法识别文本编码，请另存为 UTF-8 后导入。";if(e is System.Xml.XmlException)return "文档结构损坏或格式不支持。";if(e is InvalidDataException&&System.Text.RegularExpressions.Regex.IsMatch(e.Message,@"[\u3400-\u9fff]"))return e.Message;if(e is TimeoutException)return "文件处理超时，请尝试较小的文件。";if(e is IOException)return "无法读取文件，请确认文件完整且未被其他程序锁定。";return "导入失败，请检查文件格式和完整性。";}
  void AddGap(ref Paragraph p,FlowDocument d,string gap){
   int st=0;for(int i=0;i<gap.Length;i++){if(gap[i]!='\n'&&gap[i]!='\r')continue;if(i>st)p.Inlines.Add(new Run(gap.Substring(st,i-st)));
    if(gap[i]=='\r'&&i+1<gap.Length&&gap[i+1]=='\n')i++;if(i+1<gap.Length&&gap[i+1]=='\n'){i++;p=Para();d.Blocks.Add(p);}else p.Inlines.Add(new LineBreak());st=i+1;
   }if(st<gap.Length)p.Inlines.Add(new Run(gap.Substring(st)));
  }
  static Paragraph Para(){return new Paragraph{Margin=new Thickness(0,0,0,14),LineHeight=29,LineStackingStrategy=LineStackingStrategy.MaxHeight};}
  void BuildDocument(int offset=-1){
   documentEpoch++;ClearCompleted();segments=Segments.SplitEdge(content);silentSegments=segments.Count(x=>Prepared(x.Text).Length==0);runs.Clear();highlight=-1;
   if(offset>=0){index=segments.FindLastIndex(x=>x.Start<=offset);if(index<0)index=0;}
   index=Math.Max(0,Math.Min(index,Math.Max(0,segments.Count-1)));
   var doc=new FlowDocument{PagePadding=new Thickness(0),ColumnWidth=double.PositiveInfinity,FontFamily=UI.Font,FontSize=17.5,Foreground=UI.Ink};var p=Para();doc.Blocks.Add(p);int off=0;
   foreach(var seg in segments){if(seg.Start>off)AddGap(ref p,doc,content.Substring(off,seg.Start-off));var run=new Run(seg.Text);p.Inlines.Add(run);runs.Add(run);off=seg.Start+seg.Length;}
   if(off<content.Length)AddGap(ref p,doc,content.Substring(off));Reader.Document=doc;Reader.ScrollToHome();Highlight(true);Refresh();
  }
  int FindRun(TextPointer pos){
   var run=pos.Parent as Run;if(run!=null){int i=runs.IndexOf(run);if(i>=0)return i;}
   int l=0,r=runs.Count-1;while(l<=r){int m=(l+r)/2;if(pos.CompareTo(runs[m].ContentStart)<0)r=m-1;else if(pos.CompareTo(runs[m].ContentEnd)>0)l=m+1;else return m;}return Math.Min(Math.Max(0,l),runs.Count-1);
  }
  void Highlight(bool scroll){
   if(highlight>=0&&highlight<runs.Count)runs[highlight].ClearValue(TextElement.BackgroundProperty);
   if(index<0||index>=runs.Count)return;highlight=index;var r=runs[index];r.Background=UI.Soft;
   if(scroll){int i=index;Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{if(closing||editing||i!=index||i>=runs.Count)return;try{var q=runs[i].ContentStart.GetCharacterRect(LogicalDirection.Forward);if(q.Top<4||q.Bottom>Reader.ViewportHeight-20)Reader.ScrollToVerticalOffset(Math.Max(0,Reader.VerticalOffset+q.Top-24));}catch{}}));}
  }
  void ToggleEdit(){
   if(importing||segments.Count==0&&!editing)return;
   if(!editing){StopHere();editing=true;Editor.Text=content;Editor.Visibility=Visibility.Visible;Reader.Visibility=Visibility.Collapsed;Editor.Focus();}
   else{try{var corrected=DocumentReader.Normalize(Editor.Text);if(string.IsNullOrWhiteSpace(corrected)||!corrected.Any(char.IsLetterOrDigit)){error="没有可朗读的文字，请输入内容后再完成校对。";Refresh();return;}content=corrected;editing=false;error="";BuildDocument();if(activeReading!=null&&readingLibrary!=null)try{readingLibrary.Correct(activeReading,content,method);}catch(Exception save){System.Diagnostics.Debug.WriteLine(save);error="校对文字无法保存到阅读记录，请检查本机存储空间。";}PersistReading();RefreshRecent();PrimeOffline();}catch(Exception ex){error=ex.Message;Refresh();return;}}Refresh();
  }
  internal void ToggleFloat(){
   if(floating!=null){floating.Close();return;}
   floating=new FloatWindow();floating.SetHighlight(pref.Highlight,pref.HighlightColor);floating.Play.Click+=(s,e)=>Toggle();floating.Prev.Click+=(s,e)=>Navigate(-1);floating.Next.Click+=(s,e)=>Navigate(1);floating.ToggleModeRequested+=ToggleProgressMode;
   floating.Rate.ValueChanged+=(s,e)=>{if(floating!=null&&!floating.Syncing)SetRate((int)Math.Round(e.NewValue));};floating.Volume.ValueChanged+=(s,e)=>{if(floating!=null&&!floating.Syncing)SetVolume((int)Math.Round(e.NewValue));};
   floating.Closed+=(s,e)=>{floating=null;if(!closing)Refresh();};floating.Show();Refresh();if(media!=null)floating.SetTiming(CurrentText,mediaWords,media.PositionSeconds,Prepared(CurrentText),media.DurationSeconds);
  }
  internal void OpenSettings(){
   if(settings!=null){if(settings.WindowState==WindowState.Minimized)settings.WindowState=WindowState.Normal;settings.Activate();return;}settings=new SettingsWindow(this,pref);settings.Closed+=(s,e)=>{settings=null;SavePrefs();};settings.Show();
  }
  public void SetRate(int r){int prev=pref.Rate;pref.Rate=Math.Max(-5,Math.Min(5,r));if(prev!=pref.Rate){tempoPrepared.Clear();PrepareTempo();}Refresh();}
  public void SetHighlight(bool enabled,string color){pref.Highlight=enabled;pref.HighlightColor=color;if(floating!=null)floating.SetHighlight(enabled,color);SavePrefs();Refresh();}
  public void SetVolume(int v){pref.Volume=Math.Max(0,Math.Min(100,v));if(media!=null)media.Volume=pref.Volume/100.0;if(previewPlayer!=null)previewPlayer.Volume=pref.Volume/100.0;Refresh();}
  public void SetOcr(string s){if(OcrLanguages.Contains(s))pref.OcrLanguage=s;}
  public void ChangeVoice(string id){var selected=VoiceCatalog.Find(id);if(selected==null||id==pref.VoiceId)return;CancelPreview();bool was=state==PlaybackState.Playing||state==PlaybackState.Loading;StopHere();ClearCompleted();pref.VoiceId=id;silentSegments=segments.Count(x=>Prepared(x.Text).Length==0);SavePrefs();if(was)Begin();else{PrimeOffline();Refresh();}}
  public void AddLanguage(string code){if(VoiceCatalog.ForLanguage(code).Length==0)return;if(pref.Enabled.Add(code))SavePrefs();}
  internal void Toggle(){
   if(importing||editing||segments.Count==0)return;
   if(state==PlaybackState.Playing||state==PlaybackState.Loading){try{if(media!=null)media.Pause();state=PlaybackState.Paused;PersistReading();Refresh();}catch(Exception e){Fail("语音播放失败："+e.Message);}return;}
   if(state==PlaybackState.Paused){try{if(mediaLoaded&&media!=null){media.Play();state=PlaybackState.Playing;}else state=PlaybackState.Loading;Refresh();}catch(Exception e){Fail("语音播放失败："+e.Message);}return;}
   if(state==PlaybackState.Finished){index=0;seekOffsetNatural=0;}

   Begin();
  }
  void CloseMedia(){
   mediaLoaded=false;var m=media;media=null;mediaWords=null;if(floating!=null)floating.SetTiming(CurrentText,null,0);if(m!=null){try{m.Dispose();}catch{}}
  }
  void CancelSession(bool preserveOffset=false){
   if(!preserveOffset)seekOffsetNatural=0;
   generation++;if(session!=null){session.Cancel();session.Dispose();session=null;}CloseMedia();
   foreach(var c in buffer.Values)c.Obsolete=true;buffer.Clear();tempoPrepared.Clear();prefetchCursor=0;backgroundRefill=false;retryScheduled=false;retryDue.Clear();failedStreak=0;prefetchNotBefore=DateTime.MinValue;foregroundRetryIndex=-1;foregroundRetryCount=0;gapStarted=0;initialBuffer=false;
  }
  internal void StopHere(){CancelSession();state=PlaybackState.Idle;Refresh();}
  internal void Jump(int i,bool resume){if(importing||editing||segments.Count==0)return;if(floating!=null)floating.ResetReadingScroll();bool paused=state==PlaybackState.Paused;CancelSession();index=Math.Max(0,Math.Min(i,segments.Count-1));state=PlaybackState.Idle;PersistReading();Highlight(true);if(resume||paused)Begin(true,paused);else{PrimeOffline();Refresh();}}
  void Begin(bool seek=false,bool pausedStart=false){
   if(segments.Count==0||closing)return;CancelPreview();error="";if(!EdgeSpeech.Available){error="语音组件缺失，请完整解压程序包。";Refresh();return;}
   if(session==null||!buffer.ContainsKey(index)){CancelSession(true);session=new CancellationTokenSource();prefetchCursor=index;}initialBuffer=!seek&&!completed.ContainsKey(ClipKey(index,pref.Rate));initialStartedTicks=System.Diagnostics.Stopwatch.GetTimestamp();state=pausedStart?PlaybackState.Paused:PlaybackState.Loading;int gen=generation;var ignored=PlaySegment(gen);
  }
  void PrimeOffline(){if(closing||importing||editing||segments.Count==0||!EdgeSpeech.Available||state!=PlaybackState.Idle)return;CancelSession(true);session=new CancellationTokenSource();prefetchCursor=index;initialBuffer=true;QueueAhead(index,generation);Refresh();}
  void DescribeClip(AudioClip c,int i){
   c.Prepared=Prepared(segments[i].Text);c.Pause=segments[i].PauseAfterMs;int next=i+1;
   while(next<segments.Count&&Prepared(segments[next].Text).Length==0){c.Pause=Math.Max(c.Pause,segments[next].PauseAfterMs);next++;}
   if(next>=segments.Count)c.Pause=0;

  }
  async Task<byte[]> Generate(AudioClip clip,CancellationToken ct){ct.ThrowIfCancellationRequested();if(clip.Prepared.Length==0)return null;var sw=System.Diagnostics.Stopwatch.StartNew();var result=await EdgeSpeech.Get(clip.Prepared,pref.Voice,ct);clip.Words=result.Words;ct.ThrowIfCancellationRequested();
#if NATIVE_QA
    Console.WriteLine("synth clip="+clip.CacheKey+" duration="+WaveTiming.DurationSeconds(result.Bytes).ToString("F2")+" elapsed_ms="+sw.ElapsedMilliseconds);
#endif
    return WaveTiming.EnsureTrailingPause(result.Bytes,clip.Pause);
  }
  async Task<byte[]> CompleteGenerated(Task<byte[]> raw,AudioClip clip,int i,int gen,CancellationToken ct){
   byte[] audio=await raw;ct.ThrowIfCancellationRequested();
   if(gen!=generation||clip.Obsolete||closing)throw new OperationCanceledException();
   
   ct.ThrowIfCancellationRequested();if(clip.Obsolete||gen!=generation||closing)throw new OperationCanceledException();
   Remember(clip.CacheKey,audio,clip.Words);return audio;
  }
  void QueueOne(int i,int gen){
   if(i<0||i>=segments.Count||buffer.ContainsKey(i)||Prepared(segments[i].Text).Length==0)return;
   var c=new AudioClip{Rate=SynthesisRate,CacheKey=ClipKey(i,SynthesisRate)};DescribeClip(c,i);byte[] cached=Recall(c.CacheKey);
   if(cached!=null){c.Words=completed[c.CacheKey].Words;c.Cached=true;c.Task=Task.FromResult(cached);buffer[i]=c;return;}
   var raw=Generate(c,session.Token);c.Task=CompleteGenerated(raw,c,i,gen,session.Token);
   buffer[i]=c;
   c.Task.ContinueWith(t=>{var ignored=t.Exception;if(gen!=generation||closing||session==null)return;if(t.Status==TaskStatus.RanToCompletion){retryDue.Remove(i);failedStreak=0;PrepareTempo();if(i>index+4||i<index-1)buffer.Remove(i);ScheduleRefill(gen);Refresh();}else if(t.IsFaulted){AudioClip active;if(buffer.TryGetValue(i,out active)&&active==c)buffer.Remove(i);failedStreak=Math.Min(5,failedStreak+1);var due=DateTime.UtcNow.AddSeconds(Math.Min(30,Math.Pow(2,failedStreak)));retryDue[i]=due;if(due>prefetchNotBefore)prefetchNotBefore=due;ScheduleDelayedRefill(gen);Refresh();}},TaskScheduler.FromCurrentSynchronizationContext());
  }
  void ScheduleRefill(int gen){if(backgroundRefill||closing||gen!=generation||session==null)return;backgroundRefill=true;Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{backgroundRefill=false;if(gen==generation&&!closing&&session!=null)Refill(gen);}));}
  async void ScheduleDelayedRefill(int gen){
   if(retryScheduled||closing||gen!=generation||session==null)return;retryScheduled=true;var ct=session.Token;
   try{int delay=Math.Max(100,(int)Math.Min(30000,(prefetchNotBefore-DateTime.UtcNow).TotalMilliseconds));await Task.Delay(delay,ct);if(gen==generation&&!closing){retryScheduled=false;ScheduleRefill(gen);}}catch(OperationCanceledException){}
  }
  void Refill(int gen){
   if(gen!=generation||session==null||session.IsCancellationRequested)return;
   if(DateTime.UtcNow<prefetchNotBefore){ScheduleDelayedRefill(gen);return;}
   if(cacheSaturated&&lowDiskBlocked&&diskCacheBytes<DiskCacheLimit-1024*1024){try{if(new DriveInfo(Path.GetPathRoot(Path.GetTempPath())).AvailableFreeSpace>MinimumFreeDisk+8L*1024*1024){cacheSaturated=false;lowDiskBlocked=false;}}catch{}}
   int pending=buffer.Values.Count(x=>!x.Task.IsCompleted);int max=EdgeSpeech.Parallelism+2;EnsureTimeline();
   // Prioritize retrying earlier gaps, then generate forward. A failed network request is not a full disk.
   foreach(int i in retryDue.Keys.OrderBy(x=>x).ToArray()){
    if(pending>=max)break;if(retryDue[i]>DateTime.UtcNow)continue;
    if(HasCached(ClipKey(i,SynthesisRate))){retryDue.Remove(i);continue;}
    if(buffer.ContainsKey(i)||cacheSaturated&&i>index+5)continue;
    retryDue.Remove(i);QueueOne(i,gen);pending++;
   }
   if(prefetchCursor>=segments.Count&&!cacheSaturated&&timelinePrefix<index&&retryDue.Count==0)prefetchCursor=timelinePrefix;
   while(pending<max&&prefetchCursor<segments.Count){int i=prefetchCursor++;if(cacheSaturated&&i>index+5){prefetchCursor=i;break;}if(retryDue.ContainsKey(i)||HasCached(ClipKey(i,SynthesisRate))||buffer.ContainsKey(i)||Prepared(segments[i].Text).Length==0)continue;QueueOne(i,gen);pending++;}
   if(retryDue.Count>0&&pending<max&&retryDue.Values.Any(t=>t>DateTime.UtcNow)){prefetchNotBefore=retryDue.Values.Min();ScheduleDelayedRefill(gen);}
  }
  void QueueAhead(int from,int gen){
   if(gen!=generation||session==null||session.IsCancellationRequested)return;
   int count=0;for(int i=Math.Max(0,from);i<segments.Count&&count<4;i++){if(Prepared(segments[i].Text).Length==0)continue;count++;if(i!=index&&retryDue.ContainsKey(i))continue;QueueOne(i,gen);}
   Refill(gen);
  }
  async Task PlaySegment(int gen){
   if(gen!=generation||closing||session==null)return;
   while(index<segments.Count&&Prepared(segments[index].Text).Length==0)index++;
   if(index>=segments.Count){index=Math.Max(0,segments.Count-1);state=PlaybackState.Finished;Refresh();return;}
   Highlight(true);if(floating!=null)floating.ResetReadingScroll();if(state!=PlaybackState.Paused)state=PlaybackState.Loading;Refresh();
   CancellationToken ct=session.Token;
   try{AudioClip stale;if(buffer.TryGetValue(index,out stale)&&(stale.Task.IsFaulted||stale.Task.IsCanceled))buffer.Remove(index);QueueAhead(index,gen);AudioClip clip;if(!buffer.TryGetValue(index,out clip))throw new InvalidDataException("当前段落没有可播放的语音。");
    byte[] bytes=null;Exception synthError=null;
    try{bytes=await clip.Task;}catch(Exception ex){synthError=ex;}
    if(synthError!=null){
     if(gen!=generation||ct.IsCancellationRequested||closing)return;
     if(foregroundRetryIndex!=index){foregroundRetryIndex=index;foregroundRetryCount=0;}
     if((synthError is TimeoutException||synthError is InvalidOperationException||synthError is IOException)&&foregroundRetryCount<3){
      int attempt=++foregroundRetryCount;try{await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2,attempt)),ct);}catch(OperationCanceledException){return;}
      if(gen!=generation||closing||ct.IsCancellationRequested)return;
      AudioClip failed;if(buffer.TryGetValue(index,out failed)&&failed.Task.IsFaulted)buffer.Remove(index);
      var retry=PlaySegment(gen);return;
     }
     throw synthError;
    }
    foregroundRetryIndex=-1;foregroundRetryCount=0;if(gen!=generation||ct.IsCancellationRequested||closing)return;if(bytes==null||bytes.Length<44)throw new InvalidDataException("未生成有效的语音。");
    // Build a playback reservoir before the first unit. Import already starts this work in local mode.
    if(initialBuffer){
     double speed=Math.Max(.5,Math.Min(1.5,1+pref.Rate/10.0));
     // Buffer actual seconds of audible speech, not a fixed number of segments.
     // A faster reader consumes the same PCM reservoir sooner.
     double goal=8.0*speed;
     double seconds=WaveTiming.DurationSeconds(bytes);
     foreach(var ahead in buffer.Where(x=>x.Key>index).OrderBy(x=>x.Key).ToArray()){
      if(seconds>=goal||gen!=generation||ct.IsCancellationRequested)break;
      double elapsed=(System.Diagnostics.Stopwatch.GetTimestamp()-initialStartedTicks)*1000.0/System.Diagnostics.Stopwatch.Frequency;
      int remaining=Math.Max(0,(int)(9600-elapsed));if(remaining==0)break;
      if(!ahead.Value.Task.IsCompleted)await Task.WhenAny(ahead.Value.Task,Task.Delay(remaining,ct));
      if(ahead.Value.Task.Status!=TaskStatus.RanToCompletion||ahead.Value.Task.Result==null)break;
      seconds+=WaveTiming.DurationSeconds(ahead.Value.Task.Result);
     }
#if NATIVE_QA
     Console.WriteLine("initial_reservoir_audio_s="+seconds.ToString("F2")+" speed="+speed.ToString("F2"));
#endif
     if(gen!=generation||ct.IsCancellationRequested||closing)return;
    }
    initialBuffer=false;
    int playbackRate=pref.Rate;byte[] playBytes=bytes;double timeScale=1;if(CacheAtNaturalRate&&playbackRate!=0){playBytes=await TempoFor(clip.CacheKey,bytes,playbackRate);if(gen!=generation||ct.IsCancellationRequested||closing)return;timeScale=WaveTiming.DurationSeconds(playBytes)/Math.Max(.001,WaveTiming.DurationSeconds(bytes));}
    LastPlaybackWasCached=clip.Cached;generatedRate=playbackRate;var m=media??new PcmPlayer();media=m;m.ClearHandlers();m.Volume=pref.Volume/100.0;mediaWords=clip.Words;
    if(timeScale!=1&&mediaWords!=null)mediaWords=mediaWords.Select(x=>new SpeechWord(x.Text,x.Start*timeScale,x.End*timeScale)).ToList();bytes=playBytes;
    double startSeconds=seekOffsetNatural*timeScale;m.Open(bytes,startSeconds);seekOffsetNatural=0;mediaLoaded=true;if(floating!=null)floating.SetTiming(CurrentText,mediaWords,m.PositionSeconds,Prepared(CurrentText),WaveTiming.DurationSeconds(bytes));
    m.PositionChanged+=seconds=>{if(m==media&&!closing&&gen==generation){if(floating!=null)floating.SetPosition(seconds);RefreshTimeline();}};
    m.Ended+=(s,e)=>{if(m!=media||gen!=generation||closing)return;mediaLoaded=false;if(index+1>=segments.Count){CloseMedia();state=PlaybackState.Finished;PersistReading();Refresh();}else{gapStarted=System.Diagnostics.Stopwatch.GetTimestamp();index++;PersistReading();var ignored=PlaySegment(gen);}};
    m.Failed+=message=>{if(m==media&&gen==generation)Fail("语音播放失败："+message);};
    if(state!=PlaybackState.Paused){state=PlaybackState.Playing;m.Play();if(gapStarted!=0){LastBufferGapMs=(System.Diagnostics.Stopwatch.GetTimestamp()-gapStarted)*1000.0/System.Diagnostics.Stopwatch.Frequency;gapStarted=0;}}Refresh();
    foreach(int key in buffer.Keys.Where(k=>k<index-1).ToArray())buffer.Remove(key);
    QueueAhead(index+1,gen);PrepareTempo();
   }catch(OperationCanceledException){if(gen==generation&&!closing)Fail("语音生成已取消或超时。");}
   catch(Exception e){if(gen==generation&&!closing)Fail(e.Message);}
  }
  void Fail(string message){double resume=CurrentReadingOffset();CancelSession();seekOffsetNatural=resume;state=PlaybackState.Idle;error=message;PersistReading();Refresh();}
  void Refresh(){
   if(RootGrid==null||closing)return;
   bool can=!importing&&!editing&&segments.Count>0;string s=importing?"导入中":editing?"校对中":segments.Count==0?"等待导入":state==PlaybackState.Loading?"正在缓冲":state==PlaybackState.Playing?"朗读中":state==PlaybackState.Paused?"已暂停":state==PlaybackState.Finished?"已读完":"就绪";
   
   string play=state==PlaybackState.Playing||state==PlaybackState.Loading?"暂停":state==PlaybackState.Paused?"继续朗读":state==PlaybackState.Finished?"重新朗读":"开始朗读";
   StatusLabel.Text=s;UI.SetText(PlayButton,play);UI.SetText(FloatButton,floating==null?"悬浮窗":"关闭浮窗");UI.SetText(EditButton,editing?"完成校对":"校对文字");ModeLabel.Text="Edge 在线";ModeLabel.ToolTip="正文会由微软在线语音服务生成音频。";if(CacheLabel!=null){CacheLabel.Visibility=segments.Count==0?Visibility.Collapsed:Visibility.Visible;string prefix=segments.Count==0?"":ClipKey(0,SynthesisRate);if(prefix.Length>0){prefix=prefix.Substring(0,prefix.LastIndexOf('|')+1);int ready=completed.Count;CacheLabel.Text="缓存 "+Math.Min(100,(ready+silentSegments)*100/Math.Max(1,segments.Count))+"%";CacheLabel.ToolTip=cacheSaturated?"缓存空间已满，自动优先缓存即将朗读的段落。":retryDue.Count>0?"正在等待网络恢复，随后继续缓存。":"后台自动缓存，暂停朗读时也会继续。";}}
   PlayButton.IsEnabled=can;StopButton.IsEnabled=can&&state!=PlaybackState.Idle;ImportButton.IsEnabled=!importing&&!editing;LibraryButton.IsEnabled=readingLibrary!=null&&!importing&&!editing;EmptyImport.IsEnabled=!importing&&!editing;EditButton.IsEnabled=!importing&&(sourcePath.Length>0||editing);EditButton.Visibility=sourcePath.Length==0?Visibility.Collapsed:Visibility.Visible;OcrButton.IsEnabled=!importing&&!editing;OcrButton.Visibility=sourcePath.EndsWith(".psd",StringComparison.OrdinalIgnoreCase)?Visibility.Visible:Visibility.Collapsed;
   updating=true;RateSlider.Value=pref.Rate;VolumeSlider.Value=pref.Volume;RateLabel.Text=UI.RateText(pref.Rate);VolumeLabel.Text=pref.Volume+"%";updating=false;RefreshTimeline();
   DocumentTitle.Text=sourcePath.Length==0?"尚未导入文件":Path.GetFileNameWithoutExtension(filename);DocumentTitle.ToolTip=filename+" · "+method+" · "+content.Length+" 字符";
   DocumentInfo.Text=sourcePath.Length==0?"EPUB · PSD · TXT · DOCX · 图片":method+"  ·  "+content.Length.ToString("N0")+" 字符";
   emptyView.Visibility=sourcePath.Length==0?Visibility.Visible:Visibility.Collapsed;Reader.Visibility=sourcePath.Length>0&&!editing?Visibility.Visible:Visibility.Collapsed;Editor.Visibility=editing?Visibility.Visible:Visibility.Collapsed;
   ErrorLabel.Text=error;errorBox.Visibility=string.IsNullOrWhiteSpace(error)?Visibility.Collapsed:Visibility.Visible;
   if(floating!=null){floating.Sync(filename,segments.Count>0?segments[index].Text:"导入文件后显示原文",s+" · "+ProgressDisplay,can,PrevButton.IsEnabled,NextButton.IsEnabled,play,pref.Rate,pref.Volume,ProgressDisplay,pref.TimeMode);if(media!=null&&state==PlaybackState.Playing)floating.SetPosition(media.PositionSeconds);}
   if(settings!=null)settings.Sync();
  }

  void CancelPreview(){
   previewTicket++;previewActive=false;previewText="";previewError="";

   if(previewCts!=null){previewCts.Cancel();previewCts.Dispose();previewCts=null;}
   if(previewPlayer!=null){var old=previewPlayer;previewPlayer=null;try{old.Dispose();}catch{}}
   if(settings!=null)settings.SyncPreview(false,"","");
  }
  internal bool IsPreviewActive{get{return previewActive;}}
  public async void PreviewVoice(){
   if(importing){if(settings!=null)settings.SyncPreview(false,"","文件正在导入，请稍候。");return;}
   if(previewActive){CancelPreview();return;}
   if(!EdgeSpeech.Available){previewError="语音组件缺失，请完整解压程序包。";if(settings!=null)settings.SyncPreview(false,"",previewError);return;}
   StopHere();CancelPreview();previewActive=true;previewText="正在生成试听…";previewCts=new CancellationTokenSource();previewCts.CancelAfter(10000);var ct=previewCts.Token;int ticket=previewTicket;
   if(settings!=null)settings.SyncPreview(true,previewText,"");
   try{
    var voice=pref.Voice;string text=VoiceCatalog.Preview(voice);string baked=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"edge","previews",voice.Id+".wav");byte[] audio;string token;using(var sha=System.Security.Cryptography.SHA256.Create()){token=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").Substring(0,16);}string previewDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ListenDesk","edge-previews");string saved=Path.Combine(previewDir,voice.Id+"-"+token+".wav");if(File.Exists(baked))audio=File.ReadAllBytes(baked);else if(File.Exists(saved))audio=File.ReadAllBytes(saved);else{var result=await EdgeSpeech.Get(text,voice,ct);audio=result.Bytes;try{Directory.CreateDirectory(previewDir);File.WriteAllBytes(saved,audio);}catch{}}if(pref.Rate!=0){double scale;audio=WaveTiming.StretchSpeech(audio,1+pref.Rate/10.0,out scale);}
    if(ticket!=previewTicket||closing)return;ct.ThrowIfCancellationRequested();previewCts.CancelAfter(Timeout.Infinite);
    var player=new PcmPlayer{Volume=pref.Volume/100.0};previewPlayer=player;player.Open(audio);
    player.Ended+=(s,e)=>{if(ticket==previewTicket)CancelPreview();};player.Failed+=e=>{if(ticket==previewTicket){CancelPreview();if(settings!=null)settings.SyncPreview(false,"","试听失败："+e);}};
    previewText="试听中";if(settings!=null)settings.SyncPreview(true,previewText,"");player.Play();
   }catch(Exception e){if(ticket==previewTicket&&!closing){string message=ct.IsCancellationRequested?"该音色暂时无法生成语音，请稍后重试或更换音色。":e.Message;CancelPreview();if(settings!=null)settings.SyncPreview(false,"","试听失败："+message);}}
  }

  internal PlaybackState State{get{return state;}}
  internal int Index{get{return index;}}
  internal FloatWindow Floating{get{return floating;}}
  internal Preferences Pref{get{return pref;}}
  internal string CurrentText{get{return segments.Count>0?segments[index].Text:"";}}
  internal string ErrorText{get{return error;}}
 }
}




