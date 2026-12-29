using System;using System.IO;using System.Threading;using System.Threading.Tasks;using System.Windows;using System.Windows.Threading;using System.Diagnostics;using System.Text;using System.Linq;
namespace ListenDesk{internal static class RecoveryQA{
 static int rc=1;static void Check(bool pass,string message){if(!pass)throw new Exception(message);Console.WriteLine("PASS "+message);Console.Out.Flush();}
 static async Task Wait(Func<bool> ok,int max){var t=Stopwatch.StartNew();while(!ok()){if(t.ElapsedMilliseconds>max)throw new TimeoutException();await Task.Delay(30);}}
 [STAThread]static int Main(){Console.OutputEncoding=Encoding.UTF8;var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));Dispatcher.CurrentDispatcher.BeginInvoke(new Action(async()=>{ModernWindow w=null;try{
 var root=AppDomain.CurrentDomain.BaseDirectory;string path=Path.Combine(root,"recovery.txt");
 File.WriteAllLines(path,Enumerable.Range(0,80).Select(i=>"测试第 "+i.ToString("D4")+" 段，今天的阳光很好，我们沿着安静的街道慢慢地散步，然后在路边的小店买了一杯温水。"),Encoding.UTF8);
 w=new ModernWindow(new string[0],new Preferences{Volume=0,Rate=5,VoiceId="zh-CN-YunxiNeural"});await w.LoadFile(path,false);w.Toggle();await Wait(()=>w.StatusLabel.Text=="朗读中",25000);Check(w.Index==0,"foreground outage recovers automatically at original segment");w.Toggle();await Wait(()=>w.CompletedClipCount==80&&w.CacheLabel.Text=="缓存 100%",90000);Check(w.TimelineComplete,"background outage recovers to 100%");
 w.ChangeVoice("zh-CN-XiaoxiaoNeural");await Wait(()=>w.CompletedClipCount==80&&w.CacheLabel.Text=="缓存 100%",90000);Check(w.TimelineComplete,"switching voice automatically refreshes full cache");w.StopHere();
 bool fail=false;try{DocumentReader.Read(Path.Combine(root,"missing.epub"),"zh-Hans-CN");}catch(InvalidDataException e){fail=e.Message.Contains("缺失");}Check(fail,"broken EPUB chapter rejected instead of truncating");
 rc=0;
 }catch(Exception ex){Console.WriteLine("FAIL "+ex);Console.Out.Flush();}finally{if(w!=null)w.Close();Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background);}}));Dispatcher.Run();return rc;}
}}
