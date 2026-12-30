using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Input;
using Microsoft.Win32;

namespace ListenDesk{
 public sealed class Preferences{
  public bool Highlight=false,TimeMode=false;public string HighlightColor="#FDEB99",VoiceId="zh-CN-YunxiNeural",OcrLanguage="";public int Rate=0,Volume=100;public HashSet<string> Enabled=new HashSet<string>(VoiceCatalog.DefaultLanguages);
  internal EdgeVoice Voice{get{return VoiceCatalog.Find(VoiceId)??VoiceCatalog.All[0];}}
  static string PathName{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ListenDesk","preferences-edge-only.txt");}}
  public static Preferences Load(){var p=new Preferences();try{string path=PathName;int a;if(File.Exists(path)){var s=File.ReadAllLines(path);if(s.Length>=7){if(VoiceCatalog.Find(s[0])!=null)p.VoiceId=s[0];if(int.TryParse(s[1],out a))p.Rate=Math.Max(-5,Math.Min(5,a));if(int.TryParse(s[2],out a))p.Volume=Math.Max(0,Math.Min(100,a));p.OcrLanguage=s[3];p.Highlight=s[4]=="1";if(System.Text.RegularExpressions.Regex.IsMatch(s[5],"^#[0-9A-Fa-f]{6}$"))p.HighlightColor=s[5];foreach(var code in s[6].Split(','))if(VoiceCatalog.ForLanguage(code).Length>0)p.Enabled.Add(code);if(s.Length>=8)p.TimeMode=s[7]=="1";}}
   else{string old=Path.Combine(Path.GetDirectoryName(path),"preferences-verified-buffer-v8.txt");if(File.Exists(old)){var s=File.ReadAllLines(old);if(s.Length>=9){if(int.TryParse(s[8],out a)&&a>=0&&a<VoiceCatalog.LegacyIds.Length)p.VoiceId=VoiceCatalog.LegacyIds[a];if(int.TryParse(s[3],out a))p.Rate=Math.Max(-5,Math.Min(5,a));if(int.TryParse(s[4],out a))p.Volume=Math.Max(0,Math.Min(100,a));p.OcrLanguage=s[5];p.Highlight=s[6]=="1";if(System.Text.RegularExpressions.Regex.IsMatch(s[7],"^#[0-9A-Fa-f]{6}$"))p.HighlightColor=s[7];}}}}
   catch{}p.Enabled.Add(p.Voice.Group);return p;}
  public void Save(){string temp=null;try{Directory.CreateDirectory(Path.GetDirectoryName(PathName));temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllLines(temp,new[]{VoiceId,Rate.ToString(),Volume.ToString(),OcrLanguage??"",Highlight?"1":"0",HighlightColor,string.Join(",",Enabled.OrderBy(x=>x)),TimeMode?"1":"0"},Encoding.UTF8);if(File.Exists(PathName))File.Replace(temp,PathName,null);else File.Move(temp,PathName);}catch{}finally{if(temp!=null)try{if(File.Exists(temp))File.Delete(temp);}catch{}}}
 }
 sealed class FloatWindow:Window{
  public readonly Button Prev,Play,Next;public readonly Slider Rate,Volume;
  TextBlock current,rateValue,volumeValue,timeProgress;ScrollViewer scroll;TimedReadingView timed;bool syncing;
  Button rateButton,volumeButton,progressButton;Popup ratePopup,volumePopup;bool timeMode;public event Action ToggleModeRequested;
  public bool Syncing {get{return syncing;}}
  public FloatWindow(){
   UI.WindowDefaults(this);Title="听页 · 悬浮窗";Topmost=true;ShowInTaskbar=false;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResize;WindowStartupLocation=WindowStartupLocation.Manual;
   System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(7),UseAeroCaptionButtons=false});
   Rect a=SystemParameters.WorkArea;Width=Math.Min(320,a.Width-12);Height=Math.Min(126,a.Height-12);MinWidth=Math.Min(252,a.Width-12);MinHeight=Math.Min(90,a.Height-12);Left=Math.Max(a.Left,a.Right-Width-12);Top=Math.Max(a.Top,a.Bottom-Height-12);
   Background=UI.Paper;
   var root=UI.Grid(UI.Star);root.Margin=new Thickness(8,7,8,6);UI.Row(root,UI.Star);UI.Row(root,UI.Px(1));UI.Row(root,UI.Px(28));
   var frame=new Border{Background=UI.Paper,BorderBrush=UI.Border,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Child=root};Content=frame;
   current=UI.Text("导入文件后显示原文",15,UI.Ink);current.TextAlignment=TextAlignment.Center;current.VerticalAlignment=VerticalAlignment.Center;current.LineHeight=21;current.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;current.Cursor=Cursors.SizeAll;
   scroll=new ScrollViewer{Content=current,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(5,0,5,2),Background=Brushes.Transparent};var reading=UI.Grid(UI.Star,UI.Px(22),UI.Px(22));UI.Row(reading,UI.Px(20));UI.Row(reading,UI.Star);var textLayer=UI.Grid(UI.Star);scroll.VerticalAlignment=VerticalAlignment.Stretch;timed=new TimedReadingView{Visibility=Visibility.Collapsed,Cursor=Cursors.SizeAll};UI.Put(textLayer,scroll,0,0);UI.Put(textLayer,timed,0,0);UI.Put(reading,textLayer,1,0,3);var pin=UI.CaptionPin(this,22,20);pin.VerticalAlignment=VerticalAlignment.Top;var cross=UI.CaptionClose(this,22,20);cross.VerticalAlignment=VerticalAlignment.Top;UI.Put(reading,pin,0,1);UI.Put(reading,cross,0,2);UI.Put(root,reading,0,0);
   UI.Put(root,UI.Divider(),1,0);
   var controls=UI.Grid(UI.Px(28),UI.Px(30),UI.Px(28),UI.Star,UI.Px(40),UI.Px(40));controls.Margin=new Thickness(0,3,0,0);
   Prev=SmallButton("−10",false);Prev.Padding=new Thickness(0);Prev.Margin=new Thickness(0,0,1,0);Prev.FontSize=10.5;Prev.ToolTip="后退 10 秒";AutomationProperties.SetName(Prev,"后退十秒");
   Play=SmallButton("开始朗读",true);SetIcon(Play,"M 3,1 L 12,7 3,13 Z","开始朗读");
   Next=SmallButton("+10",false);Next.Padding=new Thickness(0);Next.Margin=new Thickness(1,0,0,0);Next.FontSize=10.5;Next.ToolTip="快进 10 秒";AutomationProperties.SetName(Next,"快进十秒");
   UI.Put(controls,Prev,0,0);UI.Put(controls,Play,0,1);UI.Put(controls,Next,0,2);
   timeProgress=UI.Text("0 / 0",11,UI.Ink);timeProgress.TextWrapping=TextWrapping.NoWrap;timeProgress.TextAlignment=TextAlignment.Center;timeProgress.VerticalAlignment=VerticalAlignment.Center;var progressBox=new Viewbox{Child=timeProgress,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,3,0),Cursor=Cursors.Hand};progressButton=SmallButton("",false);progressButton.Content=progressBox;progressButton.Background=Brushes.Transparent;progressButton.BorderBrush=Brushes.Transparent;progressButton.Padding=new Thickness(0);progressButton.Margin=new Thickness(0);progressButton.ToolTip="点击切换为时间进度";AutomationProperties.SetName(progressButton,"切换进度显示方式");progressButton.Click+=(s,e)=>{if(ToggleModeRequested!=null)ToggleModeRequested();};UI.Put(controls,progressButton,0,3);
   rateButton=SmallButton("语速",false);volumeButton=SmallButton("音量",false);
   Rate=UI.Slider(-5,5,0,"悬浮窗语速");Rate.ToolTip="语速调整将在接下来生效";rateValue=UI.Text("标准",11,UI.Muted);ratePopup=SliderPopup(rateButton,"语速",rateValue,Rate);
   Volume=UI.Slider(0,100,100,"悬浮窗音量");Volume.TickFrequency=5;Volume.SmallChange=5;volumeValue=UI.Text("100%",11,UI.Muted);volumePopup=SliderPopup(volumeButton,"音量",volumeValue,Volume);
   UI.Put(controls,rateButton,0,4);UI.Put(controls,volumeButton,0,5);
   
   UI.Put(root,controls,2,0);Prev.IsEnabled=Play.IsEnabled=Next.IsEnabled=false;
   PreviewMouseLeftButtonDown+=(s,e)=>{var pt=e.GetPosition(this);if(e.LeftButton==MouseButtonState.Pressed&&IsDragRegion(pt,ActualWidth,ActualHeight,e.OriginalSource as DependencyObject))DragFrom(s,e);};
   QueryCursor+=(s,e)=>{var pt=Mouse.GetPosition(this);if(IsDragRegion(pt,ActualWidth,ActualHeight,InputHitTest(pt) as DependencyObject)){e.Cursor=Cursors.SizeAll;e.Handled=true;}};
   Closed+=(s,e)=>{ratePopup.IsOpen=false;volumePopup.IsOpen=false;};LocationChanged+=(s,e)=>{ratePopup.IsOpen=false;volumePopup.IsOpen=false;};
  }
  internal static bool IsDragRegion(Point pt,double width,double height,DependencyObject source){
   // WindowChrome retains a 5-DIP resize border; give it one extra DIP for comfortable edge resizing.
   const double edge=6;if(width<=edge*2||height<=edge*2||pt.X<=edge||pt.Y<=edge||pt.X>=width-edge||pt.Y>=height-edge||source==null)return false;
   for(DependencyObject d=source;d!=null;){
    if(d is ButtonBase||d is ScrollBar||d is Slider||d is Thumb||d is TextBoxBase||d is ComboBox||d is MenuItem||d is System.Windows.Controls.Primitives.Popup)return false;
    if(d is Window)break;
    if(d is Visual||d is System.Windows.Media.Media3D.Visual3D)d=VisualTreeHelper.GetParent(d);
    else{var ce=d as FrameworkContentElement;d=ce!=null?ce.Parent:LogicalTreeHelper.GetParent(d);}
   }return true;
  }
  void DragFrom(object sender,MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed){try{DragMove();e.Handled=true;}catch(InvalidOperationException){}}}
  static Button SmallButton(string title,bool primary){var b=UI.Btn(title,primary,24);b.Padding=new Thickness(1);b.Margin=new Thickness(1,0,1,0);b.FontSize=11;b.FontWeight=FontWeights.Normal;b.ToolTip=title;return b;}
  static void SetIcon(Button b,string geometry,string title,bool line=false){b.Content=new System.Windows.Shapes.Path{Data=Geometry.Parse(geometry),Fill=line?Brushes.Transparent:b.Foreground,Stroke=line?b.Foreground:Brushes.Transparent,StrokeThickness=line?1.4:0,Width=13,Height=13,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};b.ToolTip=title;AutomationProperties.SetName(b,title);}
  static Popup SliderPopup(Button anchor,string label,TextBlock value,Slider slider){
   var g=UI.Grid(UI.Star,UI.Auto);UI.Row(g,UI.Auto);UI.Row(g,UI.Auto);UI.Put(g,UI.Text(label,11,UI.Muted,true),0,0);UI.Put(g,value,0,1);slider.Margin=new Thickness(0,4,0,0);UI.Put(g,slider,1,0,2);
   var panel=UI.Card(g,new Thickness(10,7,10,6),7);panel.Width=174;var p=new Popup{PlacementTarget=anchor,Placement=PlacementMode.Top,VerticalOffset=-5,AllowsTransparency=true,StaysOpen=false,Child=panel};
   anchor.Click+=(s,e)=>{if(p.IsOpen)p.IsOpen=false;else{p.IsOpen=true;slider.Focus();}};slider.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){p.IsOpen=false;anchor.Focus();e.Handled=true;}};return p;
  }
  public void SetHighlight(bool enabled,string color){timed.SetMarker(enabled,color);}
  public void ResetReadingScroll(){scroll.ScrollToTop();timed.SetPosition(0);}
  public void SetTiming(string text,IList<SpeechWord> words,double seconds,string prepared=null,double duration=0){timed.SetClip(text,words,prepared,duration);bool follow=timed.HasExactTiming||duration>0;timed.Visibility=follow?Visibility.Visible:Visibility.Collapsed;scroll.Visibility=follow?Visibility.Collapsed:Visibility.Visible;timed.SetPosition(seconds);}
  public void SetPosition(double seconds){if(timed.Visibility==Visibility.Visible)timed.SetPosition(seconds);}
  public void SetPlaybackTime(string time,bool prev,bool next,bool useTime=false){
   if(timeProgress.Text!=time)timeProgress.Text=time;Prev.IsEnabled=prev;Next.IsEnabled=next;
   if(timeMode!=useTime||!object.Equals(progressButton.ToolTip,useTime?"点击切换为段落进度":"点击切换为时间进度")||!useTime&&Prev.Content is string){
    timeMode=useTime;if(useTime){Prev.Content="−10";Prev.ToolTip="后退 10 秒";AutomationProperties.SetName(Prev,"后退十秒");Next.Content="+10";Next.ToolTip="快进 10 秒";AutomationProperties.SetName(Next,"快进十秒");}
    else{SetIcon(Prev,"M 2,2 L 4,2 4,12 2,12 Z M 11,2 L 5,7 11,12 Z","上一段");SetIcon(Next,"M 10,2 L 12,2 12,12 10,12 Z M 3,2 L 9,7 3,12 Z","下一段");}
    progressButton.ToolTip=useTime?"点击切换为段落进度":"点击切换为时间进度";AutomationProperties.SetName(progressButton,(useTime?"播放时间 ":"朗读段数 ")+time+"，点击切换进度方式");
   }
  }
  public void Sync(string name,string text,string info,bool can,bool prev,bool next,string play,int rate,int volume,string time="0 / 0",bool useTime=false){
   if(current.Text!=text){current.Text=text;scroll.ScrollToTop();SetTiming(text,null,0);}
   SetPlaybackTime(time,prev,next,useTime);AutomationProperties.SetHelpText(current,name+" · "+info);Play.IsEnabled=can;Prev.IsEnabled=prev;Next.IsEnabled=next;
   if(!object.Equals(Play.ToolTip,play))SetIcon(Play,play=="暂停"?"M 3,1 L 6,1 6,13 3,13 Z M 9,1 L 12,1 12,13 9,13 Z":"M 3,1 L 12,7 3,13 Z",play);
   syncing=true;Rate.Value=rate;Volume.Value=volume;rateValue.Text=UI.RateText(rate);volumeValue.Text=volume+"%";rateButton.ToolTip="语速 · "+rateValue.Text;volumeButton.ToolTip="音量 · "+volumeValue.Text;syncing=false;
  }
 }
 sealed class OcrOption{public string Tag;public OcrOption(string tag){Tag=tag;}public override string ToString(){try{return System.Globalization.CultureInfo.GetCultureInfo(Tag).NativeName;}catch{return Tag;}}}
 sealed class SettingsWindow:Window{
  readonly ModernWindow main;readonly Preferences pref;bool syncing;CheckBox markerToggle;TextBox markerColor;Border colorSample;
  Button done,preview,addLanguage;ComboBox voice,ocr,language,extraLanguage;TextBlock rateLabel,volumeLabel,previewStatus,updateStatus;Slider rate,vol;Border extraPanel;TextBox languageSearch;string currentGroup="";
  public SettingsWindow(ModernWindow owner,Preferences p){
   main=owner;pref=p;Title="朗读设置";ShowInTaskbar=true;WindowStartupLocation=WindowStartupLocation.CenterScreen;ResizeMode=ResizeMode.CanResize;UI.WindowDefaults(this);Rect a=SystemParameters.WorkArea;Width=Math.Min(470,a.Width-20);Height=Math.Min(550,a.Height-20);MinWidth=Math.Min(340,a.Width-20);MinHeight=Math.Min(300,a.Height-20);
   var root=UI.Grid(UI.Star);root.Margin=new Thickness(20,16,20,16);UI.Row(root,UI.Auto);UI.Row(root,UI.Star);UI.Row(root,UI.Auto);Content=root;
   var heading=UI.Text("朗读设置",21,UI.Ink,true);heading.Margin=new Thickness(0,0,0,14);UI.Put(root,heading,0,0);
   var col=new StackPanel{Orientation=Orientation.Vertical,Margin=new Thickness(0,0,7,0)};var scr=new ScrollViewer{Content=col,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};UI.Put(root,scr,1,0);
   col.Children.Add(Label("朗读语言"));var langRow=UI.Grid(UI.Star,UI.Auto);language=UI.Combo("朗读语言");UI.Put(langRow,language,0,0);addLanguage=UI.Btn("添加语言",false,36);addLanguage.Margin=new Thickness(7,0,0,0);UI.Put(langRow,addLanguage,0,1);col.Children.Add(langRow);
   var extra=new StackPanel();languageSearch=new TextBox{Height=30,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,0,6,0),BorderBrush=UI.Border,Foreground=UI.Ink,ToolTip="搜索语种"};AutomationProperties.SetName(languageSearch,"搜索语言");extra.Children.Add(languageSearch);var extraRow=UI.Grid(UI.Star,UI.Auto);extraRow.Margin=new Thickness(0,6,0,0);extraLanguage=UI.Combo("其他语言");UI.Put(extraRow,extraLanguage,0,0);var add=UI.Btn("添加",true,36);add.Margin=new Thickness(6,0,0,0);UI.Put(extraRow,add,0,1);extra.Children.Add(extraRow);extraPanel=UI.Card(extra,new Thickness(9),7);extraPanel.Margin=new Thickness(0,6,0,0);extraPanel.Visibility=Visibility.Collapsed;col.Children.Add(extraPanel);
   Action updateExtra=()=>{extraLanguage.Items.Clear();string query=languageSearch.Text.Trim();foreach(var code in VoiceCatalog.Languages.Where(x=>!pref.Enabled.Contains(x)&&(query.Length==0||VoiceCatalog.LanguageName(x).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||x.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)))extraLanguage.Items.Add(new LanguageOption(code));extraLanguage.SelectedIndex=extraLanguage.Items.Count>0?0:-1;add.IsEnabled=extraLanguage.SelectedIndex>=0;};languageSearch.TextChanged+=(s,e)=>updateExtra();addLanguage.Click+=(s,e)=>{extraPanel.Visibility=extraPanel.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;if(extraPanel.Visibility==Visibility.Visible){languageSearch.Text="";updateExtra();languageSearch.Focus();}};add.Click+=(s,e)=>{var item=extraLanguage.SelectedItem as LanguageOption;if(item==null)return;main.AddLanguage(item.Code);var choice=VoiceCatalog.Preferred(item.Code);if(choice!=null)main.ChangeVoice(choice.Id);extraPanel.Visibility=Visibility.Collapsed;Sync();};
   language.SelectionChanged+=(s,e)=>{if(syncing)return;var item=language.SelectedItem as LanguageOption;if(item==null||item.Code==pref.Voice.Group)return;var choice=VoiceCatalog.Preferred(item.Code);if(choice!=null)main.ChangeVoice(choice.Id);};
   var privacy=UI.Text("联网朗读 · 正文发送至微软语音服务",12,UI.Muted);privacy.Margin=new Thickness(0,5,0,0);privacy.ToolTip="朗读的文字会发送至微软语音服务。";col.Children.Add(privacy);
   col.Children.Add(Label("朗读音色"));var voiceRow=UI.Grid(UI.Star,UI.Auto);voice=UI.Combo("朗读音色");UI.Put(voiceRow,voice,0,0);preview=UI.Btn("试听",false,36);preview.MinWidth=88;preview.Margin=new Thickness(7,0,0,0);preview.Click+=(sender,args)=>main.PreviewVoice();UI.Put(voiceRow,preview,0,1);col.Children.Add(voiceRow);previewStatus=UI.Text("",11,UI.Muted);previewStatus.Visibility=Visibility.Collapsed;previewStatus.Margin=new Thickness(0,5,0,0);col.Children.Add(previewStatus);voice.SelectionChanged+=(s,e)=>{if(!syncing&&voice.SelectedItem is EdgeVoice)main.ChangeVoice(((EdgeVoice)voice.SelectedItem).Id);};
   var speedHeader=UI.Grid(UI.Star,UI.Auto);speedHeader.Margin=new Thickness(0,15,0,3);UI.Put(speedHeader,UI.Text("语速",13,UI.Ink,true),0,0);rateLabel=UI.Text("",12,UI.Muted);UI.Put(speedHeader,rateLabel,0,1);col.Children.Add(speedHeader);rate=UI.Slider(-5,5,pref.Rate,"朗读语速");rate.ToolTip="语速调整将在接下来生效";col.Children.Add(rate);rate.ValueChanged+=(s,e)=>{if(!syncing)main.SetRate((int)e.NewValue);};
   var volumeHeader=UI.Grid(UI.Star,UI.Auto);volumeHeader.Margin=new Thickness(0,15,0,3);UI.Put(volumeHeader,UI.Text("音量",13,UI.Ink,true),0,0);volumeLabel=UI.Text("",12,UI.Muted);UI.Put(volumeHeader,volumeLabel,0,1);col.Children.Add(volumeHeader);vol=UI.Slider(0,100,pref.Volume,"朗读音量");vol.TickFrequency=5;vol.SmallChange=5;col.Children.Add(vol);vol.ValueChanged+=(s,e)=>{if(!syncing)main.SetVolume((int)e.NewValue);};
   col.Children.Add(Label("悬浮窗荧光笔"));
   markerToggle=new CheckBox{Content="标记正在朗读的行",IsChecked=pref.Highlight,Foreground=UI.Ink,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,1,0,6)};col.Children.Add(markerToggle);
   var palette=new WrapPanel{Margin=new Thickness(0,2,0,5)};
   foreach(string hex in new[]{"#FDEB99","#FFC5DB","#BCDDFB","#BAE8C6","#DCC9FA","#FFCDAA"}){
    string chosen=hex;var swatch=UI.Btn("",false,28);swatch.Width=30;swatch.Margin=new Thickness(0,0,6,4);swatch.Padding=new Thickness(4);swatch.Content=new Border{Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(chosen)),CornerRadius=new CornerRadius(3),Width=18,Height=14};swatch.ToolTip=chosen;AutomationProperties.SetName(swatch,"荧光笔颜色 "+chosen);swatch.Click+=(o,e)=>{main.SetHighlight(pref.Highlight,chosen);Sync();};palette.Children.Add(swatch);
   }col.Children.Add(palette);
   var colorRow=UI.Grid(UI.Auto,UI.Star,UI.Auto);colorRow.Margin=new Thickness(0,3,0,4);colorSample=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,7,0),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(pref.HighlightColor))};UI.Put(colorRow,colorSample,0,0);
   markerColor=new TextBox{Text=pref.HighlightColor,MaxLength=7,Height=30,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,0,6,0),BorderBrush=UI.Border,Foreground=UI.Ink};AutomationProperties.SetName(markerColor,"自定义荧光笔颜色 HEX");UI.Put(colorRow,markerColor,0,1);var applyColor=UI.Btn("应用",false,30);applyColor.Margin=new Thickness(6,0,0,0);UI.Put(colorRow,applyColor,0,2);col.Children.Add(colorRow);
   Action apply=()=>{string value=markerColor.Text.Trim();if(!value.StartsWith("#"))value="#"+value;if(System.Text.RegularExpressions.Regex.IsMatch(value,"^#[0-9a-fA-F]{6}$")){main.SetHighlight(pref.Highlight,value.ToUpperInvariant());Sync();}else{markerColor.Text=pref.HighlightColor;markerColor.SelectAll();}};applyColor.Click+=(o,e)=>apply();markerColor.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){apply();e.Handled=true;}};
   markerToggle.Checked+=(o,e)=>{if(!syncing)main.SetHighlight(true,pref.HighlightColor);};markerToggle.Unchecked+=(o,e)=>{if(!syncing)main.SetHighlight(false,pref.HighlightColor);};
   col.Children.Add(Label("图片识别语言"));ocr=UI.Combo("图片识别语言");foreach(var x in main.OcrLanguages)ocr.Items.Add(new OcrOption(x));if(ocr.Items.Count==0)ocr.Items.Add("未安装系统识别语言");col.Children.Add(ocr);col.Children.Add(Label("关于 ListenDesk"));updateStatus=UI.Text("版本 "+AutoUpdate.VersionText,12,UI.Muted);updateStatus.TextWrapping=TextWrapping.Wrap;col.Children.Add(updateStatus);UpdateStatus(AutoUpdate.Status);
   var feedbackRow=UI.Grid(UI.Star,UI.Auto);feedbackRow.Margin=new Thickness(0,8,0,0);var feedback=UI.Btn("问题反馈",false,34);feedback.HorizontalContentAlignment=HorizontalAlignment.Left;UI.Put(feedbackRow,feedback,0,0);var copyFeedback=UI.Btn("复制邮箱",false,34);copyFeedback.Margin=new Thickness(7,0,0,0);UI.Put(feedbackRow,copyFeedback,0,1);col.Children.Add(feedbackRow);
   var feedbackStatus=UI.Text("",12,UI.Muted);feedbackStatus.TextWrapping=TextWrapping.Wrap;feedbackStatus.Visibility=Visibility.Collapsed;col.Children.Add(feedbackStatus);
   feedback.Click+=(s,e)=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(FeedbackUri()){UseShellExecute=true});feedbackStatus.Text="请在邮件中填写问题后发送。";}catch{feedbackStatus.Text="未找到邮件应用，可复制反馈邮箱后使用网页邮箱发送。";}feedbackStatus.Visibility=Visibility.Visible;};
   copyFeedback.Click+=(s,e)=>{try{Clipboard.SetText(FeedbackAddress);feedbackStatus.Text="反馈邮箱已复制。";}catch{feedbackStatus.Text=FeedbackAddress;}feedbackStatus.Visibility=Visibility.Visible;};
   ocr.SelectionChanged+=(s,e)=>{if(!syncing&&ocr.SelectedItem is OcrOption)main.SetOcr(((OcrOption)ocr.SelectedItem).Tag);};
   done=UI.Btn("完成",true,40);done.Margin=new Thickness(0,12,0,0);done.Click+=(s,e)=>Close();UI.Put(root,done,2,0);UI.AddCaption(this);
   Sync();
  }
  internal const string FeedbackAddress="irislynn@dotmail.com";
  internal static string FeedbackUri(){return "mailto:"+FeedbackAddress+"?subject="+Uri.EscapeDataString("ListenDesk 问题反馈")+"&body="+Uri.EscapeDataString("软件版本："+AutoUpdate.VersionText+"\r\n\r\n问题描述：\r\n");}
  public void SyncPreview(bool active,string state,string err){UI.SetText(preview,active?(state.StartsWith("正在生成")?"取消":"停止"):"试听");previewStatus.Text=string.IsNullOrWhiteSpace(err)?state:err;previewStatus.Foreground=string.IsNullOrWhiteSpace(err)?UI.Muted:UI.Danger;previewStatus.Visibility=string.IsNullOrWhiteSpace(previewStatus.Text)?Visibility.Collapsed:Visibility.Visible;}
  internal void UpdateStatus(string state){if(updateStatus!=null)updateStatus.Text="版本 "+AutoUpdate.VersionText+" · "+(!AutoUpdate.UpdatesEnabled?"源码构建 · 不连接更新服务":(string.IsNullOrWhiteSpace(state)?"自动检查更新":state));}
  TextBlock Label(string s){var l=UI.Text(s,13,UI.Ink,true);l.Margin=new Thickness(0,12,0,6);return l;}
  public void Sync(){
   syncing=true;var groups=VoiceCatalog.Languages.Where(x=>pref.Enabled.Contains(x)).ToArray();if(language.Items.Count!=groups.Length||!language.Items.Cast<LanguageOption>().Select(x=>x.Code).SequenceEqual(groups)){language.Items.Clear();foreach(var code in groups)language.Items.Add(new LanguageOption(code));}language.SelectedIndex=Array.IndexOf(groups,pref.Voice.Group);addLanguage.IsEnabled=VoiceCatalog.Languages.Any(x=>!pref.Enabled.Contains(x));
   if(currentGroup!=pref.Voice.Group||voice.Items.Count==0){currentGroup=pref.Voice.Group;voice.Items.Clear();foreach(var v in VoiceCatalog.ForLanguage(currentGroup))voice.Items.Add(v);}voice.SelectedItem=pref.Voice;
   if(markerToggle!=null){markerToggle.IsChecked=pref.Highlight;if(!markerColor.IsKeyboardFocused)markerColor.Text=pref.HighlightColor;colorSample.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(pref.HighlightColor));}rate.Value=pref.Rate;vol.Value=pref.Volume;rateLabel.Text=UI.RateText(pref.Rate);volumeLabel.Text=pref.Volume+"%";
   int selected=-1;for(int i=0;i<ocr.Items.Count;i++){var o=ocr.Items[i] as OcrOption;if(o!=null&&o.Tag==pref.OcrLanguage){selected=i;break;}}ocr.SelectedIndex=selected<0?0:selected;syncing=false;
  }
 }
}
