using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace ListenDesk {
 public sealed class ReadingEntry {
  public string Id{get;set;} public string Path{get;set;} public string Method{get;set;}
  public string FileHash{get;set;} public long FileLength{get;set;} public long FileWriteTicks{get;set;}
  public string TextHash{get;set;} public bool Corrected{get;set;}
  public int Segment{get;set;} public int SegmentCount{get;set;} public double Offset{get;set;}
  public string VoiceId{get;set;} public bool Finished{get;set;} public bool Pinned{get;set;}
  public long LastOpened{get;set;}
 }
 public sealed class FileFingerprint {
  public string Hash; public long Length,Ticks;
  public static FileFingerprint Read(string path) {
   var f=new FileInfo(path);long count=f.Length,ticks=f.LastWriteTimeUtc.Ticks;
   string hash;using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))using(var sha=SHA256.Create())hash=ReadingLibrary.Hex(sha.ComputeHash(s));
   f.Refresh();if(!f.Exists||f.Length!=count||f.LastWriteTimeUtc.Ticks!=ticks)throw new IOException("File changed during import");
   return new FileFingerprint{Hash=hash,Length=count,Ticks=ticks};
  }
 }
 // One independent metadata file per document, with an immutable extracted-text
 // revision; no original-file copy, no cloud calls. A crash can leave an old safe revision.
 internal sealed class ReadingLibrary {
  readonly string root;readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=65536};
  readonly Dictionary<string,ReadingEntry> entries=new Dictionary<string,ReadingEntry>(StringComparer.Ordinal);
  internal static string DefaultDirectory {get{return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ListenDesk","reading-library");}}
  internal ReadingLibrary(string directory) {
   root=System.IO.Path.GetFullPath(directory);Directory.CreateDirectory(root);
   foreach(string file in Directory.EnumerateFiles(root,"*.json"))try{
    var x=json.Deserialize<ReadingEntry>(File.ReadAllText(file,Encoding.UTF8));
    if(x!=null&&IsId(x.Id)&&System.IO.Path.GetFileName(file)==x.Id+".json"&&IsHash(x.TextHash)&&IsHash(x.FileHash)&&!string.IsNullOrWhiteSpace(x.Path)){entries[x.Id]=x;}
   }catch{}
  }
  static bool IsId(string s){Guid id;return Guid.TryParseExact(s,"N",out id);}
  static bool IsHash(string s){return s!=null&&s.Length==64&&s.All(c=>c>='0'&&c<='9'||c>='a'&&c<='f');}
  internal static string Hex(byte[] x){return BitConverter.ToString(x).Replace("-","").ToLowerInvariant();}
  static string HashText(string text){using(var h=SHA256.Create())return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(text)));}
  string MetaPath(string id){if(!IsId(id))throw new InvalidDataException();return System.IO.Path.Combine(root,id+".json");}
  string TextPath(string id,string hash){if(!IsId(id)||!IsHash(hash))throw new InvalidDataException();return System.IO.Path.Combine(root,id+"-"+hash+".txt");}
  static void AtomicWrite(string path,string text){
   string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{
    using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var w=new StreamWriter(fs,new UTF8Encoding(false))){w.Write(text);w.Flush();fs.Flush(true);}
    if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
   }finally{if(File.Exists(tmp))try{File.Delete(tmp);}catch{}}
  }
  internal List<ReadingEntry> List(string query=""){return entries.Values.Where(x=>string.IsNullOrEmpty(query)||System.IO.Path.GetFileName(x.Path).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0).OrderByDescending(x=>x.Pinned).ThenByDescending(x=>x.LastOpened).ToList();}
  internal ReadingEntry Find(string path,FileFingerprint identity){return entries.Values.Where(x=>string.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase)&&x.FileHash==identity.Hash).OrderByDescending(x=>x.LastOpened).FirstOrDefault();}
  internal ReadingEntry FastFind(string path){
   try{var f=new FileInfo(path);if(!f.Exists)return null;return entries.Values.Where(x=>string.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase)&&x.FileLength==f.Length&&x.FileWriteTicks==f.LastWriteTimeUtc.Ticks).OrderByDescending(x=>x.LastOpened).FirstOrDefault();}catch{return null;}
  }
  bool Present(ReadingEntry item){return item!=null&&entries.ContainsKey(item.Id)&&File.Exists(MetaPath(item.Id));}
  void Mutate(ReadingEntry item,Action change){
   string before=json.Serialize(item);try{change();Save(item);}catch{
    var prior=json.Deserialize<ReadingEntry>(before);foreach(var prop in typeof(ReadingEntry).GetProperties())prop.SetValue(item,prop.GetValue(prior,null),null);throw;
   }
  }
  internal ReadingEntry Add(string path,FileFingerprint ident,string text,string method){
   if(string.IsNullOrWhiteSpace(text)||text.Length>DocumentReader.TextCharacterLimit)throw new InvalidDataException("Invalid reading text");
   var item=new ReadingEntry{Id=Guid.NewGuid().ToString("N"),Path=path,FileHash=ident.Hash,FileLength=ident.Length,FileWriteTicks=ident.Ticks,Method=method,LastOpened=DateTime.UtcNow.Ticks,TextHash=HashText(text)};
   AtomicWrite(TextPath(item.Id,item.TextHash),text);
   Save(item);entries[item.Id]=item;return item;
  }
  internal string ReadText(ReadingEntry item){
   if(!Present(item))throw new FileNotFoundException("Reading record removed");
   var text=File.ReadAllText(TextPath(item.Id,item.TextHash),Encoding.UTF8);
   if(text.Length>DocumentReader.TextCharacterLimit||HashText(text)!=item.TextHash)throw new InvalidDataException("Reading text damaged");
   return text;
  }
  void Save(ReadingEntry item){AtomicWrite(MetaPath(item.Id),json.Serialize(item));}
  internal void Touch(ReadingEntry item){if(!Present(item))return;Mutate(item,()=>item.LastOpened=DateTime.UtcNow.Ticks);}
  internal void Progress(ReadingEntry item,int segment,int count,double offset,string voice,bool finished){
   if(!Present(item))return;segment=Math.Max(0,Math.Min(segment,Math.Max(0,count-1)));offset=double.IsNaN(offset)||double.IsInfinity(offset)?0:Math.Max(0,offset);
   if(item.Segment==segment&&item.SegmentCount==count&&Math.Abs(item.Offset-offset)<.25&&item.VoiceId==voice&&item.Finished==finished)return;
   Mutate(item,()=>{item.Segment=segment;item.SegmentCount=count;item.Offset=offset;item.VoiceId=voice;item.Finished=finished;item.LastOpened=DateTime.UtcNow.Ticks;});
  }
  internal void Correct(ReadingEntry item,string text,string method){
   if(!Present(item))return;if(string.IsNullOrWhiteSpace(text)||text.Length>DocumentReader.TextCharacterLimit)throw new InvalidDataException("Invalid reading text");
   string old=item.TextHash,newHash=HashText(text);
   if(old!=newHash)AtomicWrite(TextPath(item.Id,newHash),text);
   Mutate(item,()=>{item.TextHash=newHash;item.Corrected=true;item.Method=method;item.Offset=0;item.Finished=false;item.LastOpened=DateTime.UtcNow.Ticks;});
   if(old!=newHash)try{File.Delete(TextPath(item.Id,old));}catch{}
  }
  internal void Pin(ReadingEntry item,bool value){if(!Present(item))return;Mutate(item,()=>item.Pinned=value);}
  internal bool Relink(ReadingEntry item,string path,FileFingerprint identity){
   if(!Present(item)||identity.Hash!=item.FileHash)return false;Mutate(item,()=>{item.Path=path;item.FileLength=identity.Length;item.FileWriteTicks=identity.Ticks;});return true;
  }
  internal void Remove(ReadingEntry item){
   if(!Present(item))return;File.Delete(MetaPath(item.Id));entries.Remove(item.Id);
   foreach(string file in Directory.EnumerateFiles(root,item.Id+"-*.txt"))try{File.Delete(file);}catch{}
  }
 }
}
