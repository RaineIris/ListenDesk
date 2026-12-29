using System;using System.IO;using System.Linq;using System.Threading;using System.Threading.Tasks;using System.Windows;using System.Windows.Controls;using System.Windows.Media;using System.Windows.Media.Imaging;using System.Windows.Threading;using System.Diagnostics;using System.Text;using System.Reflection;
namespace ListenDesk { internal static class TimelineQA {
 static int code=1,pass=0;static void Check(bool a,string s){if(!a)throw new Exception(s);Console.WriteLine("PASS "+(++pass)+" "+s);Console.Out.Flush();}
 static async Task Wait(Func<bool> test,int limit){var t=Stopwatch.StartNew();while(!test()){if(t.ElapsedMilliseconds>limit)throw new TimeoutException("QA wait "+limit);await Task.Delay(25);}}
 static T Field<T>(object o,string n){return (T)o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);}
 static void Render(FrameworkElement root,int w,int h,string path){root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(root);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(path))enc.Save(f);}
 [STAThread]static int Main(string[] args){Console.OutputEncoding=Encoding.UTF8;var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));Dispatcher.CurrentDispatcher.BeginInvoke(new Action(async()=>{ModernWindow w=null;FloatWindow floating=null;try{
 var dir=args[0];Directory.CreateDirectory(dir);var p=Path.Combine(dir,"timeline-sample.txt");File.WriteAllText(p,"昨夜的雨慢慢停了，街道的旧书店亮起了温柔的灯，窗边坐着一个读书的人，她把手中的书轻轻翻到下一页，望着窗外的行人。\n\n午后的阳光落在桌角，风穿过长长的走廊，店主站起来整理书架，又把一本蓝色封面的书放回原处，准备迎接新的客人。\n\n天色渐渐暗了，远处的路灯一盏一盏亮起来，店主关上窗户，收拾好手边的纸张，最后给自己倒了一杯热茶。",Encoding.UTF8);
 var pref=new Preferences{Volume=0,Rate=0,TimeMode=true};w=new ModernWindow(new string[0],pref);
 Check(w.ProgressLabel.Text=="00:00 / --:--"&&!w.Seek.IsEnabled,"empty timeline shows no invented duration");
 await w.LoadFile(p,false);Check(w.SegmentCount>=3,"document has multiple underlying recording units");Check(w.ProgressLabel.Text.Contains("--:--"),"total time unknown while caching");
 var sw=Stopwatch.StartNew();await Wait(()=>w.TimelineSeconds>0||!string.IsNullOrWhiteSpace(w.ErrorText),30000);if(!w.TimelineComplete){w.SeekSeconds(1);Check(Math.Abs(w.TimelinePosition-1)<.16&&w.ProgressLabel.Text.Contains("--:--"),"partial cache allows exact seek but leaves total unknown");w.Jump(2,false);}await Wait(()=>w.TimelineComplete||!string.IsNullOrWhiteSpace(w.ErrorText),30000);w.SeekSeconds(0);Check(w.TimelineComplete,"all exact durations known after caching in "+sw.Elapsed.TotalSeconds.ToString("F2")+"s");
 double total=w.TimelineSeconds;await Wait(()=>Math.Abs(w.Seek.Maximum-total)<.1&&!w.ProgressLabel.Text.Contains("--:--"),2000);Check(total>15&&Math.Abs(w.Seek.Maximum-total)<.1&&!w.ProgressLabel.Text.Contains("--:--"),"real total duration "+total.ToString("F2")+"s and slider uses seconds "+w.ProgressLabel.Text);
 Check(w.Index==0&&Math.Abs(w.TimelinePosition)<.1,"initial position starts at zero");
 // Click play, advance inside a clip, and verify actual PCM position rather than only UI.
 w.Toggle();await Wait(()=>w.StatusLabel.Text=="朗读中",10000);await Task.Delay(600);Check(w.TimelinePosition>.3,"live elapsed time advances");
 w.Toggle();await Wait(()=>w.StatusLabel.Text=="已暂停",1000);double paused=w.TimelinePosition;await Task.Delay(450);Check(Math.Abs(w.TimelinePosition-paused)<.2,"pause holds exact playback time");
 double seek=5;w.SeekSeconds(seek);await Wait(()=>w.StatusLabel.Text=="已暂停"&&Field<bool>(w,"mediaLoaded"),2000);
 var player=Field<PcmPlayer>(w,"media");Check(Math.Abs(w.TimelinePosition-seek)<.16&&player.PositionSeconds>4.7,"paused second-level seek actually moves PCM position");
 int count=w.CompletedClipCount;w.SetRate(5);Check(Math.Abs(w.TimelineSeconds-total/1.5)<.05&&Math.Abs(w.TimelinePosition-seek/1.5)<.2,"1.5x rescales total and current position without changing source point");
 Check(w.CompletedClipCount==count,"rate adjustment keeps generated audio");
 // Change speed and seek later in the file; underlying units are selected automatically.
 double target=Math.Min(w.TimelineSeconds-1,12);w.SeekSeconds(target);await Wait(()=>Field<bool>(w,"mediaLoaded"),3000);Check(w.StatusLabel.Text=="已暂停"&&Math.Abs(w.TimelinePosition-target)<.2&&w.Index>0,"cross-segment precise seek at 1.5x keeps pause");
 w.Toggle();await Wait(()=>w.StatusLabel.Text=="朗读中",1000);var after=w.TimelinePosition;await Task.Delay(450);Check(w.TimelinePosition>after+.15,"resumes from sought position");
 // Back by ten seconds using the actual main window control.
 var before=w.TimelinePosition;w.PrevButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Wait(()=>Field<bool>(w,"mediaLoaded")&&w.StatusLabel.Text=="朗读中",3000);Check(Math.Abs(w.TimelinePosition-Math.Max(0,before-10))<.7,"actual previous button seeks back 10s from play");
 w.Toggle();await Wait(()=>w.StatusLabel.Text=="已暂停",1000);
 w.SetRate(-5);Check(Math.Abs(w.TimelineSeconds-total*2)<.1,"0.5x total duration doubles");
 w.SetRate(0);Check(Math.Abs(w.TimelineSeconds-total)<.05,"normal rate restores exact total");
 w.SeekSeconds(7);await Wait(()=>Field<bool>(w,"mediaLoaded"),3000);Check(Math.Abs(w.TimelinePosition-7)<.2,"second precision after multiple speed changes");
 Check(w.CompletedClipCount==count,"dragging and speed changes do not synthesize cached text again");
 typeof(ModernWindow).GetMethod("AdjustLayout",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(w,null);Render((FrameworkElement)w.Content,600,445,Path.Combine(dir,"timeline-min.png"));Render((FrameworkElement)w.Content,1110,665,Path.Combine(dir,"timeline-normal.png"));
 floating=new FloatWindow();floating.Sync("sample",w.CurrentText,"已暂停",true,true,true,"继续朗读",0,100,w.ProgressLabel.Text,true);Render((FrameworkElement)floating.Content,252,124,Path.Combine(dir,"timeline-floating-min.png"));Render((FrameworkElement)floating.Content,400,180,Path.Combine(dir,"timeline-floating-wide.png"));
 Check(floating.Prev.ToolTip.ToString().Contains("10 秒")&&floating.Next.ToolTip.ToString().Contains("10 秒"),"floating transport has 10-second skip controls");floating.Close();floating=null;
 w.StopButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(w.Index==0&&Math.Abs(w.TimelinePosition)<.2&&w.StatusLabel.Text=="就绪","actual stop resets time to start");
 w.SeekSeconds(4);Check(Math.Abs(w.TimelinePosition-4)<.2&&w.StatusLabel.Text=="就绪","seek while stopped changes start without playing");w.Toggle();await Wait(()=>Field<bool>(w,"mediaLoaded"),3000);Check(w.TimelinePosition>=3.9&&w.StatusLabel.Text=="朗读中","play starts from stopped seek point");
 code=0;Console.WriteLine("COMPLETE "+pass+" tests; total source seconds="+total.ToString("F2"));
 }catch(Exception e){Console.WriteLine("FAIL after "+pass+" "+e);}finally{if(floating!=null)floating.Close();if(w!=null)w.Close();Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);}}));Dispatcher.Run();return code;}
 }}