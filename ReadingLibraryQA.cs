using System;using System.IO;using System.Linq;using System.Threading;using System.Threading.Tasks;using System.Windows;using System.Windows.Controls;using System.Windows.Media;using System.Windows.Media.Imaging;using System.Windows.Threading;using System.Diagnostics;using System.Text;using System.Reflection;
namespace ListenDesk {
 internal static class ReadingLibraryQA {
 static int result=1,passed=0;
 static void Check(bool yes,string name){if(!yes)throw new Exception(name);Console.WriteLine("PASS "+(++passed)+" "+name);Console.Out.Flush();}
 static async Task Wait(Func<bool> check,int ms){var sw=Stopwatch.StartNew();while(!check()){if(sw.ElapsedMilliseconds>ms)throw new TimeoutException("wait "+ms);await Task.Delay(50);}}
 static void Render(FrameworkElement root,int w,int h,string path){root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(root);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(path))enc.Save(f);}
 static void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
 [STAThread]static int Main(string[] args){Console.OutputEncoding=Encoding.UTF8;
 var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
 Dispatcher.CurrentDispatcher.BeginInvoke(new Action(async()=>{ModernWindow first=null,second=null;LibraryWindow pane=null;try{
  string qa=args[0];Directory.CreateDirectory(qa);string storeDir=Path.Combine(qa,"library");
  string source=Path.Combine(qa,"2026 阅读样例.txt"),other=Path.Combine(qa,"另一份资料.txt"),moved=Path.Combine(qa,"移动后的文档.txt");
  string text=string.Join("\n\n",Enumerable.Range(1,9).Select(n=>"第"+n+"段，今天读了一篇关于图书馆的文章，窗外阳光很好，我们准备从这里继续阅读。"));
  File.WriteAllText(source,text,Encoding.UTF8);File.WriteAllText(other,"另一份文档，供测试搜索与错误定位。",Encoding.UTF8);
  var library=new ReadingLibrary(storeDir);first=new ModernWindow(new string[0],new Preferences{Volume=0,TimeMode=true},library);
  Check(library.List().Count==0,"first launch starts without history");
  var fid=Guid.NewGuid().ToString("N");var payload=FeedbackClient.Payload(fid,"反馈示例");Check(payload.Contains(fid)&&payload.Contains(AutoUpdate.VersionText)&&payload.Contains("反馈示例")&&!payload.Contains(source),"feedback sends only receipt, version and typed message");Check(AutoUpdate.SuppressMergedNotice(true)&&!AutoUpdate.SuppressMergedNotice(false),"merged announcement only for users who have not started the library release");
  Check(ModernWindow.IsReadyToast("退出时自动更新")&&!ModernWindow.IsReadyToast("已是最新版")&&!ModernWindow.IsReadyToast("正在下载更新…")&&!ModernWindow.IsReadyToast("暂时无法检查更新"),"toast only for verified ready update");var pp=UpdateToastWindow.Place(new Rect(0,0,1280,800),new Rect(938,658,320,126),320,76);Check(pp.Y+76<658&&pp.X>=0,"toast anchored above floating reader without covering it");var top=UpdateToastWindow.Place(new Rect(0,0,1024,768),new Rect(0,0,252,90),320,76);Check(top.Y>90&&top.X>=0,"toast moves below floating reader near screen top");var toast=new UpdateToastWindow(null,null);Check(!toast.ShowActivated&&!toast.ShowInTaskbar&&toast.Topmost,"toast does not activate or appear in taskbar");Render((FrameworkElement)toast.Content,320,76,Path.Combine(qa,"update-toast.png"));toast.Close();
  int attempts=0;string firstReceipt=null;var fw=new FeedbackPanel(()=>{},(rid,msg,ct)=>{attempts++;if(firstReceipt==null)firstReceipt=rid;else Check(rid==firstReceipt,"retry uses same receipt");if(attempts==1)throw new InvalidOperationException();return Task.FromResult(0);});Check(!fw.SendButton.IsEnabled,"empty feedback cannot be submitted");fw.MessageBox.Text="测试反馈";Render(fw,470,550,Path.Combine(qa,"feedback.png"));await fw.Submit();Check(fw.MessageBox.Text=="测试反馈"&&fw.SendButton.IsEnabled,"failed feedback preserves typed content and enables retry");await fw.Submit();Check(fw.Status.Text.Contains("已发送")&&!fw.SendButton.IsEnabled,"success shown in application, duplicate send disabled");fw.Cancel();
  var settings=new SettingsWindow(first,first.Pref);Render((FrameworkElement)settings.Content,470,550,Path.Combine(qa,"settings-feedback-entry.png"));Render((FrameworkElement)settings.Content,340,300,Path.Combine(qa,"settings-feedback-entry-min.png"));Check(settings.FeedbackEntry.IsEnabled&&settings.FeedbackEntry.Visibility==Visibility.Visible&&settings.FeedbackEntry.ActualWidth>=108,"feedback entry fixed in settings header");settings.OpenFeedback();Check(settings.FeedbackPage.Visibility==Visibility.Visible&&settings.Title=="问题反馈"&&settings.MinHeight>=400,"feedback replaces settings inside same window and maintains useful minimum height");Render((FrameworkElement)settings.Content,470,550,Path.Combine(qa,"settings-feedback-page.png"));Render((FrameworkElement)settings.Content,340,420,Path.Combine(qa,"settings-feedback-page-min.png"));settings.FeedbackPage.MessageBox.Text="draft";settings.BackToSettings();Check(settings.FeedbackPage.Visibility==Visibility.Collapsed&&settings.Title=="朗读设置"&&settings.FeedbackPage.MessageBox.Text=="draft","back returns to settings and keeps unsent draft");settings.Close();
  await first.LoadFile(source,false);Check(first.ActiveReading!=null&&library.List().Count==1&&first.SegmentCount>=3,"import creates a single reading record");
  Check(File.ReadAllText(source,Encoding.UTF8)==text,"original document untouched");
  first.Jump(2,false);await Wait(()=>first.TimelineSeconds>0,12000);
  await Wait(()=>first.TimelineComplete,12000);
  first.SeekSeconds(Math.Min(first.TimelineSeconds-.5,6.2));int index=first.ReadingIndex;double offset=first.ReadingOffset;
  Check(offset>.15&&!first.ReadingIsPlaying,"seek restores nonzero within-segment position without playing");
  first.Close();first=null;var reopened=new ReadingLibrary(storeDir);var entry=reopened.List()[0];
  Check(entry.Segment==index&&Math.Abs(entry.Offset-offset)<.25,"exact segment and natural seconds checkpoint persisted");
  second=new ModernWindow(new string[0],new Preferences{Volume=0,TimeMode=true},reopened);
  Render((FrameworkElement)second.Content,600,445,Path.Combine(qa,"recent-min.png"));Render((FrameworkElement)second.Content,1110,665,Path.Combine(qa,"recent-wide.png"));
  await second.OpenReading(entry);Check(second.ReadingIndex==index&&Math.Abs(second.ReadingOffset-offset)<.25&&!second.ReadingIsPlaying,"new window loads exact position, never autoplay");
  await Wait(()=>second.TimelineComplete,12000);second.Toggle();await Wait(()=>second.StatusLabel.Text=="朗读中",5000);double before=second.TimelinePosition;await Task.Delay(4600);var crashStore=new ReadingLibrary(storeDir);var snapshot=crashStore.List()[0];Check(snapshot.Segment>index||snapshot.Offset>offset+.12,"independent store sees live checkpoint before graceful shutdown");second.Toggle();
  Check(second.TimelinePosition>before+.12&&second.StatusLabel.Text=="已暂停","playback resumes from saved point and pauses");
  Click(second.EditButton);second.Editor.Text=text+"\n\n这是校对后新增的文字。";Click(second.EditButton);Check(second.ReadingContent.Contains("校对后新增"),"existing correction UI updates reading");
  await second.LoadFile(other,false);Check(reopened.List().Count==2&&reopened.List("另一份").Count==1,"library searchable and new documents retained");
  var corrected=reopened.List().First(e=>e.Id==entry.Id);reopened.Pin(corrected,true);Check(reopened.List()[0].Id==entry.Id,"pin moves document to top");
  Check(!reopened.Relink(corrected,other,FileFingerprint.Read(other)),"wrong document cannot replace original");
  File.Move(source,moved);Check(reopened.Relink(corrected,moved,FileFingerprint.Read(moved)),"identical moved original relinked");
  await second.OpenReading(corrected);Check(second.ReadingContent.Contains("校对后新增")&&!second.ReadingIsPlaying,"corrected text preserved, no re-OCR required");
  string recordId=corrected.Id;await second.LoadFile(moved,false);Check(second.ActiveReading.Id==recordId&&reopened.List().Count==2,"same original reimport uses cached corrected text not a duplicate");
  File.Move(moved,source);await second.OpenReading(corrected);Check(second.ReadingContent.Contains("校对后新增"),"cached text readable when original temporarily missing");
  Check(reopened.Relink(corrected,source,FileFingerprint.Read(source)),"restore original path");
  pane=new LibraryWindow(null,reopened,async e=>await second.OpenReading(e),e=>{},()=>{});
  typeof(LibraryWindow).GetMethod("Draw",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(pane,null);
  Render((FrameworkElement)pane.Content,470,340,Path.Combine(qa,"library-min.png"));Render((FrameworkElement)pane.Content,700,570,Path.Combine(qa,"library-wide.png"));pane.Close();pane=null;
  Render((FrameworkElement)second.Content,600,445,Path.Combine(qa,"reader-min.png"));Render((FrameworkElement)second.Content,1110,665,Path.Combine(qa,"reader-wide.png"));
  reopened.Remove(corrected);Check(File.Exists(source)&&!reopened.List().Any(e=>e.Id==recordId),"remove deletes record, never original");
  second.Close();second=null;var final=new ReadingLibrary(storeDir);Check(final.List().Count==1&&!final.List().Any(e=>e.Id==recordId),"removed record cannot be recreated by close checkpoint");
  File.WriteAllText(Path.Combine(storeDir,"invalid.json"),"{broken",Encoding.UTF8);Check(new ReadingLibrary(storeDir).List().Count==1,"damaged metadata cannot invalidate other documents");
  Check(!Directory.GetFiles(storeDir,"*.tmp").Any(),"atomic writes leave no temp records behind");
  result=0;Console.WriteLine("COMPLETE "+passed+" checks");
 }catch(Exception ex){Console.WriteLine("FAIL "+ex);}finally{if(pane!=null)pane.Close();if(first!=null)first.Close();if(second!=null)second.Close();Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);}}));Dispatcher.Run();return result;}
 }
}
