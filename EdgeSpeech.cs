using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Web.Script.Serialization;
using System.Globalization;
using System.Linq;
namespace ListenDesk{
 internal static class EdgeSpeech{
  public static EdgeVoice[] Voices{get{return VoiceCatalog.All;}}
  static string Root{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"edge");}}
  public static bool Available{get{return File.Exists(Path.Combine(Root,"python","python.exe"))&&File.Exists(Path.Combine(Root,"edge_bridge.py"));}}
  internal sealed class Result{public byte[] Bytes;public List<SpeechWord> Words;}
  // Two independent persistent workers. This bounds network concurrency and isolates a failed worker.
  internal const int Parallelism=2;
  sealed class WorkerSlot {
   internal Process Process;
   internal void Stop(){var p=Interlocked.Exchange(ref Process,null);if(p==null)return;try{p.StandardInput.Close();if(!p.WaitForExit(150))p.Kill();}catch{}finally{p.Dispose();}}
   internal async Task<Process> Ensure(CancellationToken ct){if(Process!=null&&!Process.HasExited)return Process;Stop();var p=new Process{StartInfo=new ProcessStartInfo(Path.Combine(Root,"python","python.exe"),"\""+Path.Combine(Root,"edge_bridge.py")+"\""){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Root,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8}};p.ErrorDataReceived+=(s,e)=>{};if(!p.Start())throw new InvalidOperationException("无法启动在线语音组件。");Process=p;p.BeginErrorReadLine();if(await ReadLine(p,10000,ct)!="READY")throw new InvalidOperationException("在线语音组件启动失败。");return p;}
  }
  static readonly WorkerSlot[] slots=Enumerable.Range(0,Parallelism).Select(i=>new WorkerSlot()).ToArray();
  static readonly ConcurrentQueue<WorkerSlot> available=new ConcurrentQueue<WorkerSlot>(slots);
  static readonly SemaphoreSlim gate=new SemaphoreSlim(Parallelism,Parallelism);
  static EdgeSpeech(){AppDomain.CurrentDomain.ProcessExit+=(s,e)=>{foreach(var slot in slots)slot.Stop();};}
  static async Task<string> ReadLine(Process p,int timeout,CancellationToken ct){var read=p.StandardOutput.ReadLineAsync();if(await Task.WhenAny(read,Task.Delay(timeout,ct))!=read){ct.ThrowIfCancellationRequested();throw new TimeoutException("在线朗读请求超时。");}return await read;}
  static async Task<WorkerSlot> Rent(CancellationToken ct){await gate.WaitAsync(ct);WorkerSlot slot;if(!available.TryDequeue(out slot)){gate.Release();throw new InvalidOperationException("语音工作队列异常。");}return slot;}
  static void Return(WorkerSlot slot){available.Enqueue(slot);gate.Release();}
  internal static string FriendlyError(string detail){string s=(detail??"").ToLowerInvariant();if(s.Contains("closed the connection")||s.Contains("no audio")||s.Contains("1006"))return "该音色暂时无法生成语音，请稍后重试或更换音色。";if(s.Contains("429")||s.Contains("rate limit"))return "语音服务繁忙，请稍后重试或换一个音色。";if(s.Contains("timeout")||s.Contains("timed out"))return "语音生成超时，请稍后重试。";if(s.Contains("connect")||s.Contains("network")||s.Contains("dns"))return "无法连接语音服务，请检查网络。";return "语音生成失败，请稍后重试或更换音色。";}
  public static async Task WarmAsync(){if(!Available)return;var slot=await Rent(CancellationToken.None);try{await slot.Ensure(CancellationToken.None);}catch{slot.Stop();}finally{Return(slot);}}
  public static async Task<Result> Get(string text,EdgeVoice voice,CancellationToken ct){
   if(!Available)throw new InvalidOperationException("在线语音组件缺失。");ct.ThrowIfCancellationRequested();
   var slot=await Rent(ct);
   try{using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct)){deadline.CancelAfter(24000);try{return await GetCore(slot,text,voice,deadline.Token);}catch(OperationCanceledException){if(ct.IsCancellationRequested)throw;throw new TimeoutException("语音生成超时，请稍后重试。");}}}finally{Return(slot);}
  }
  static async Task<Result> GetCore(WorkerSlot slot,string text,EdgeVoice voice,CancellationToken ct){
    var j=new JavaScriptSerializer{MaxJsonLength=16000000};string msg=j.Serialize(new{text=Convert.ToBase64String(Encoding.UTF8.GetBytes(text)),voice=voice.Id});Exception last=null;
    for(int attempt=0;attempt<2;attempt++){try{
     ct.ThrowIfCancellationRequested();var p=await slot.Ensure(ct);using(ct.Register(()=>{try{if(!p.HasExited)p.Kill();}catch{}})){await p.StandardInput.WriteLineAsync(msg);await p.StandardInput.FlushAsync();string response=await ReadLine(p,12000,ct);ct.ThrowIfCancellationRequested();var d=j.DeserializeObject(response) as Dictionary<string,object>;if(d==null)throw new InvalidDataException("在线语音返回无效数据。");if(d.ContainsKey("error")){string detail=Convert.ToString(d["error"]);Debug.WriteLine("Edge error: "+detail);throw new InvalidOperationException(FriendlyError(detail));}byte[] wav=Convert.FromBase64String((string)d["wav"]);if(wav.Length<44)throw new InvalidDataException("在线语音为空。");var words=new List<SpeechWord>();foreach(object item in (object[])d["words"]){var t=(object[])item;words.Add(new SpeechWord((string)t[0],Convert.ToDouble(t[1],CultureInfo.InvariantCulture),Convert.ToDouble(t[2],CultureInfo.InvariantCulture)));}return new Result{Bytes=wav,Words=words};}
    }catch(OperationCanceledException){slot.Stop();throw;}catch(Exception ex){last=ex;slot.Stop();ct.ThrowIfCancellationRequested();}if(attempt==0)await Task.Delay(250,ct);}
    if(last is TimeoutException)throw new TimeoutException("语音生成超时，请稍后重试。");if(last is InvalidOperationException&&new[]{"该音色暂时无法生成语音，请稍后重试或更换音色。","语音服务繁忙，请稍后重试或换一个音色。","无法连接语音服务，请检查网络。","语音生成失败，请稍后重试或更换音色。","在线语音组件启动失败。","无法启动在线语音组件。"}.Contains(last.Message))throw last;Debug.WriteLine(last);throw new InvalidOperationException("语音服务返回异常，请稍后重试或更换音色。");
  }
 }
}

