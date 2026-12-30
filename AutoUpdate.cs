using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ListenDesk {
 internal static class AutoUpdate {
  internal const long BuildVersion=2026123003L;
#if LISTENDESK_OFFICIAL
  internal static readonly bool UpdatesEnabled=true;
#else
  internal static readonly bool UpdatesEnabled=false;
#endif
  internal const string BaseUrl="https://listendesk-updates.pages.dev/";
  const string PublicKey=@"<RSAKeyValue><Modulus>zhNKaGtk9YbhQL0BmN3lGvYP/3kwzzrzFrXoOM1iHMEr+G2E8ZObs+pmI+G05idKE9rDF7CjK1MXCyvFz4ouAumT62QeD4QRtkDvf1hv3YL751ry8EFFW9ctLi81kTLZAWpUU0E3wjmlooYEdEvLhypmvyC6hCiVKs8kQV03ta9M8DIT5flDtIl6dhVLaHqKnIhLp9pJiMW00072CFY7ouMz7sqTHclqGM1cn9ezttKu4NSTyxz0xYxdwcFaGw5XgzesOYNbF3VoH+GVK4WoHZtR3JVZfIJP91cStAEWKN4fqo5DrIyY/a1fh2+eI4zGIPP1nlOTB2PY8/GsAQwex719Fn/ZNCfgxBOLiceZBJtJBQQSvmzkbmk7zWCK4+FK+2FXfnxKnbwQq+Bt9uK16EjXZS9OgIAkjZ8m0WtNtpx6yT3RBJ4nlC8EfHbm7s3ZKdQ1QNoa1yNFiOojbcn1UNGl6YGY6XCueCS4FdKwER3TFM5SnK3e8MstaC/LFaoZ</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
  const long MaxFile=32L*1024*1024, MaxTotal=128L*1024*1024;
  const int MaxManifest=256*1024;
  static readonly object Sync=new object();
  static string ready;
  static volatile string status="";
  internal static string Status{get{return status;}}
  internal static string VersionText{get{string v=BuildVersion.ToString();return v.Substring(0,4)+"."+v.Substring(4,2)+"."+v.Substring(6,2)+"."+v.Substring(8);}}
  internal static event Action<string> StatusChanged;
  static void Notify(string value){status=value;var h=StatusChanged;if(h!=null)try{h(value);}catch{}}

  static CancellationTokenSource stop=new CancellationTokenSource();
  internal class SignedEnvelope { public string payload{get;set;} public string signature{get;set;} }
  internal class Release {public long version{get;set;} public UpdateFile[] files{get;set;} public string[] notes{get;set;} }
  internal class UpdateFile {public string path{get;set;} public string sha256{get;set;} public long size{get;set;} }
  static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=MaxManifest};}
  static string Hash(string path){using(var sha=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
  static bool CheckHash(string path,UpdateFile f){try{return File.Exists(path)&&new FileInfo(path).Length==f.size&&Hash(path)==f.sha256;}catch{return false;}}
  static bool SafePath(string p){
   if(string.IsNullOrEmpty(p)||p.Length>220||p.IndexOf('\\')>=0||p.IndexOf(':')>=0||p.Any(char.IsControl)||p.Split('/').Any(x=>string.IsNullOrEmpty(x)||x=="."||x==".."||x.EndsWith(".")||x.EndsWith(" ")||x.IndexOfAny(Path.GetInvalidFileNameChars())>=0))return false;
   return p=="ListenDesk.exe"||p=="使用说明.txt"||p=="朗读示例.txt"||p.StartsWith("edge/",StringComparison.Ordinal);
  }
  static bool IsReparse(string p){return File.Exists(p)||Directory.Exists(p)?(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0:false;}
  internal static string Resolve(string root,string relative){
   if(!SafePath(relative))throw new InvalidDataException("Invalid update file path");
   root=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
   string file=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
   if(!file.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||IsReparse(root))throw new InvalidDataException("Unsafe update destination");
   string partial=root;foreach(var part in relative.Split('/')){partial=Path.Combine(partial,part);if(IsReparse(partial))throw new InvalidDataException("Unsafe linked update path");}
   return file;
  }
  internal static Release ValidateEnvelope(byte[] envelope,long current){
   if(envelope==null||envelope.Length>MaxManifest)throw new InvalidDataException("Invalid release envelope");
   var wire=Json().Deserialize<SignedEnvelope>(Encoding.UTF8.GetString(envelope));if(wire==null)throw new InvalidDataException("Missing release envelope");
   byte[] payload=Convert.FromBase64String(wire.payload),sig=Convert.FromBase64String(wire.signature);
   using(var rsa=new RSACryptoServiceProvider()){rsa.PersistKeyInCsp=false;rsa.FromXmlString(PublicKey);if(!rsa.VerifyData(payload,CryptoConfig.MapNameToOID("SHA256"),sig))throw new CryptographicException("Invalid release signature");}
   var release=Json().Deserialize<Release>(Encoding.UTF8.GetString(payload));
   if(release==null||release.version<=current||release.files==null||release.files.Length==0||release.files.Length>1000)throw new InvalidDataException("Invalid or old release version");
   var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
   foreach(var f in release.files){if(f==null||!SafePath(f.path)||!paths.Add(f.path)||f.sha256==null||f.sha256.Length!=64||f.sha256.Any(c=>!("0123456789abcdef".Contains(c)))||f.size<=0||f.size>MaxFile)throw new InvalidDataException("Invalid release asset");total+=f.size;if(total>MaxTotal)throw new InvalidDataException("Release too large");}
   if(release.notes==null||release.notes.Length>12||release.notes.Any(n=>string.IsNullOrWhiteSpace(n)||n.Length>160))throw new InvalidDataException("Invalid release notes");
   if(!paths.Contains("ListenDesk.exe"))throw new InvalidDataException("Release must contain the application");
   return release;
  }
  static string Root{get{return AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);}}
  static long InstalledVersion(string root){return BuildVersion;}
  static Release PendingNotice(string root){try{var r=ValidateEnvelope(File.ReadAllBytes(Path.Combine(root,".listendesk-update-notice")),0);return r.version==BuildVersion?r:null;}catch{return null;}}
  static bool WasUpdated(string root){return PendingNotice(root)!=null;}
  internal static bool SuppressMergedNotice(bool hadReadingLibrary){return (BuildVersion==2026123002L||BuildVersion==2026123003L)&&hadReadingLibrary;}
  internal static string[] TakeNotice(){
   var r=PendingNotice(Root);if(r==null)return null;
   try{File.Delete(Path.Combine(Root,".listendesk-update-notice"));return r.notes;}catch{return null;}
  }
  internal static bool IsInstall(string root){return Directory.Exists(root)&&!IsReparse(root)&&File.Exists(Path.Combine(root,"ListenDesk.exe"))&&File.Exists(Path.Combine(root,"edge","python","python.exe"));}
  static async Task<byte[]> Download(HttpClient client,string relative,int max,CancellationToken ct){
   var url=new Uri(new Uri(BaseUrl),relative);
   if(!url.AbsoluteUri.StartsWith(BaseUrl,StringComparison.Ordinal))throw new InvalidDataException("Unexpected update URL");
   using(var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false)){
    response.EnsureSuccessStatusCode();if(response.Content.Headers.ContentLength.HasValue&&response.Content.Headers.ContentLength.Value>max)throw new InvalidDataException("Update asset too large");
    using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))using(var output=new MemoryStream()){
     var buf=new byte[32768];int n;while((n=await input.ReadAsync(buf,0,buf.Length,ct).ConfigureAwait(false))>0){if(output.Length+n>max)throw new InvalidDataException("Update asset too large");output.Write(buf,0,n);}return output.ToArray();
    }
   }
  }
  internal static string AssetUrl(Release release,UpdateFile f){return "releases/"+release.version+"/"+string.Join("/",f.path.Split('/').Select(Uri.EscapeDataString));}
  internal static void Start(){if(!UpdatesEnabled||!IsInstall(Root))return;if(WasUpdated(Root))Notify("已更新 · "+VersionText);Task.Run(async()=>{try{while(!stop.IsCancellationRequested){await CheckAsync(Root,stop.Token).ConfigureAwait(false);lock(Sync){if(ready!=null)break;}await Task.Delay(TimeSpan.FromMinutes(30),stop.Token).ConfigureAwait(false);}}catch(OperationCanceledException){}});}
  static async Task CheckAsync(string root,CancellationToken ct){
   string stage=null;
   try{
    // Background-only, no silent executable replacement while reading.
    await Task.Delay(1000,ct).ConfigureAwait(false);
    using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)){
     timeout.CancelAfter(TimeSpan.FromMinutes(5));var token=timeout.Token;
     using(var handler=new HttpClientHandler{AllowAutoRedirect=false})using(var client=new HttpClient(handler)){client.Timeout=TimeSpan.FromSeconds(45);
      ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
      byte[] manifest=await Download(client,"manifest.json?version="+BuildVersion,MaxManifest,token).ConfigureAwait(false);
      Release release=ValidateEnvelope(manifest,0);if(release.version<=InstalledVersion(root)){if(!WasUpdated(root))Notify("已是最新版");return;}Notify("正在下载更新…");
      stage=Path.Combine(Path.GetTempPath(),"ListenDesk-update-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);File.WriteAllBytes(Path.Combine(stage,"manifest.json"),manifest);
      var assets=Path.Combine(stage,"assets");Directory.CreateDirectory(assets);
      foreach(var f in release.files){
       string target=Resolve(root,f.path);
       var to=Resolve(assets,f.path);Directory.CreateDirectory(Path.GetDirectoryName(to));
       if(CheckHash(target,f))File.Copy(target,to);
       else {byte[] data=await Download(client,AssetUrl(release,f),(int)f.size,token).ConfigureAwait(false);File.WriteAllBytes(to,data);}
       if(!CheckHash(to,f))throw new CryptographicException("Update file checksum mismatch");
      }
      lock(Sync){if(!ct.IsCancellationRequested){ready=stage;stage=null;Notify("退出时自动更新");}}
     }
    }
   }catch(Exception e){Debug.WriteLine("Update check: "+e.Message);if(!ct.IsCancellationRequested&&!WasUpdated(root))Notify("暂时无法检查更新");}
   finally{if(stage!=null)Cleanup(stage);}
  }
  static bool IsStage(string dir){try{return Path.GetFileName(dir).StartsWith("ListenDesk-update-",StringComparison.Ordinal)&&string.Equals(Path.GetFullPath(Path.GetDirectoryName(dir)).TrimEnd(Path.DirectorySeparatorChar),Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase)&&!IsReparse(dir);}catch{return false;}}
  static void Cleanup(string dir){try{if(IsStage(dir)&&Directory.Exists(dir))Directory.Delete(dir,true);}catch{}}
  internal static void AfterExit(){
   string stage;
   lock(Sync){stop.Cancel();stage=ready;ready=null;}
   if(stage==null)return;
   try{
    string helper=Path.Combine(stage,"UpdateHelper.exe");File.Copy(Path.Combine(Root,"ListenDesk.exe"),helper);
    string target=Convert.ToBase64String(Encoding.UTF8.GetBytes(Root));
    var p=Process.Start(new ProcessStartInfo(helper,"--apply-update "+target+" "+Process.GetCurrentProcess().Id){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=stage});if(p!=null)p.Dispose();
   }catch(Exception e){Debug.WriteLine("Update helper: "+e.Message);Cleanup(stage);}
  }
  internal static bool TryHandle(string[] args){
   if(args.Length<1||args[0]!="--apply-update")return false;
   if(!IsStage(Root)||!string.Equals(Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName),"UpdateHelper.exe",StringComparison.OrdinalIgnoreCase))return true;
   try{
    if(args.Length!=3)return true;
    string target=Encoding.UTF8.GetString(Convert.FromBase64String(args[1]));int pid;if(!int.TryParse(args[2],out pid)||pid<=0)return true;
    if(!Path.GetFileName(Root).StartsWith("ListenDesk-update-",StringComparison.Ordinal)||!IsInstall(target))return true;
    try{using(var parent=Process.GetProcessById(pid)){if(!parent.WaitForExit(30000))return true;}}catch(ArgumentException){}
    // Do not replace files while another copy of this installation is still open.
    foreach(var other in Process.GetProcessesByName("ListenDesk"))using(other){try{if(string.Equals(other.MainModule.FileName,Path.Combine(target,"ListenDesk.exe"),StringComparison.OrdinalIgnoreCase))return true;}catch{}}
    ApplyStaged(Root,target,InstalledVersion(target));
   }catch(Exception e){Debug.WriteLine("Update install: "+e.Message);}
   finally{Cleanup(Root);}return true;
  }
  internal static void ApplyStaged(string stage,string target,long current){
   if(!IsInstall(target))throw new InvalidDataException("Not a ListenDesk installation");
   Release release=ValidateEnvelope(File.ReadAllBytes(Path.Combine(stage,"manifest.json")),current);
   var assets=Path.Combine(stage,"assets");foreach(var f in release.files)if(!CheckHash(Resolve(assets,f.path),f))throw new CryptographicException("Invalid staged asset");
   // Prepare all verified replacements before committing, and install exe last.
   var changes=new List<Change>();
   string suffix=".ld-update-"+Guid.NewGuid().ToString("N");
   bool success=false;
   try{
    foreach(var f in release.files.OrderBy(f=>f.path=="ListenDesk.exe"?1:0)){
     string dest=Resolve(target,f.path);if(CheckHash(dest,f))continue;Directory.CreateDirectory(Path.GetDirectoryName(dest));
     var c=new Change{Target=dest,Temp=dest+suffix+".new",Backup=dest+suffix+".bak",Existed=File.Exists(dest)};changes.Add(c);
     File.Copy(Resolve(assets,f.path),c.Temp);if(!CheckHash(c.Temp,f))throw new IOException("Staged copy verification failed");
    }
    foreach(var c in changes){if(c.Existed)File.Replace(c.Temp,c.Target,c.Backup,true);else File.Move(c.Temp,c.Target);c.Committed=true;}
    // The executable's version is authoritative; this marker only informs the UI.
    success=true;
    try{File.Copy(Path.Combine(stage,"manifest.json"),Path.Combine(target,".listendesk-update-notice"),true);}catch{}
   }catch{
    foreach(var c in Enumerable.Reverse(changes)){if(!c.Committed)continue;try{if(c.Existed)File.Replace(c.Backup,c.Target,null,true);else File.Delete(c.Target);}catch{}}
    throw;
   }finally{foreach(var c in changes){try{if(File.Exists(c.Temp))File.Delete(c.Temp);}catch{}if(success)try{if(File.Exists(c.Backup))File.Delete(c.Backup);}catch{}}}
  }
  class Change {public string Target,Temp,Backup;public bool Existed,Committed;}
 }
}

