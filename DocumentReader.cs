using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Xml;
using System.Xml.Linq;
#if !PORTABLE_TEST
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using Windows.Globalization;
using Windows.Foundation;
using Windows.Storage.Streams;
#endif

namespace ListenDesk {
 public class ImportResult {
  public string Text, Method;
  public ImportResult(string t,string m){Text=t;Method=m;}
 }
 public static class DocumentReader {
  const int Limit=16*1024*1024;
  public const int TextCharacterLimit=3000000;
  static byte[] ReadBounded(Stream source,int limit,string message){using(var m=new MemoryStream()){var buffer=new byte[65536];int n;while((n=source.Read(buffer,0,buffer.Length))>0){if(m.Length+n>limit)throw new InvalidDataException(message);m.Write(buffer,0,n);}return m.ToArray();}}
  static byte[] ReadTextFile(string path){using(var stream=File.OpenRead(path)){if(stream.Length>Limit)throw new InvalidDataException("文本文件过大；请按章节分开导入。");return ReadBounded(stream,Limit,"文本文件过大；请按章节分开导入。");}}
  public static ImportResult Read(string path, string ocrLanguage, bool forceOcr=false){
   switch(Path.GetExtension(path).ToLowerInvariant()){
    case ".txt": case ".md": return new ImportResult(Normalize(Decode(ReadTextFile(path))),"文本");
    case ".epub": return new ImportResult(ReadEpub(path),"EPUB");
    case ".docx": return new ImportResult(ReadDocx(path),"Word 文档");
    case ".psd": return ReadPsd(path,ocrLanguage,forceOcr);
    #if !PORTABLE_TEST
    case ".png": case ".jpg": case ".jpeg": case ".bmp": return new ImportResult(ReadImage(path,ocrLanguage),"图片文字识别");
#endif
    default: throw new InvalidDataException("暂不支持此文件格式。");
   }
  }
  public static string Normalize(string t){
   t=t??"";if(t.Length>TextCharacterLimit)throw new InvalidDataException("正文超过 300 万字符，请按章节分开导入。");
   var result=new StringBuilder(t.Length);
   for(int i=0;i<t.Length;i++){
    char c=t[i];if(c=='\0'||c=='\uFEFF')continue;
    if(c=='\r'||c=='\n'){if(c=='\r'&&i+1<t.Length&&t[i+1]=='\n')i++;
     while(result.Length>0&&(result[result.Length-1]==' '||result[result.Length-1]=='\t'||result[result.Length-1]=='\u00a0'))result.Length--;
     if(result.Length<2||result[result.Length-1]!='\n'||result[result.Length-2]!='\n')result.Append('\n');continue;
    }
    result.Append(c);
   }
   return result.ToString().Trim();
  }
  public static string Decode(byte[] a){
   if(a.Length>Limit)throw new InvalidDataException("文本文件过大；请按章节分开导入。");
   if(a.Length>=4&&a[0]==255&&a[1]==254&&a[2]==0&&a[3]==0)return new UTF32Encoding(false,true,true).GetString(a,4,a.Length-4);if(a.Length>=4&&a[0]==0&&a[1]==0&&a[2]==254&&a[3]==255)return new UTF32Encoding(true,true,true).GetString(a,4,a.Length-4);if(a.Length>=2&&a[0]==255&&a[1]==254)return new System.Text.UnicodeEncoding(false,true,true).GetString(a,2,a.Length-2);if(a.Length>=2&&a[0]==254&&a[1]==255)return new System.Text.UnicodeEncoding(true,true,true).GetString(a,2,a.Length-2);
   if(a.Length>=4 && a[1]==0 && a[3]==0)return new System.Text.UnicodeEncoding(false,false,true).GetString(a);
   if(a.Length>=4 && a[0]==0 && a[2]==0)return new System.Text.UnicodeEncoding(true,false,true).GetString(a);
   using(var m=new MemoryStream(a))using(var r=new StreamReader(m,new UTF8Encoding(false,true),true)){
    try{return r.ReadToEnd();}catch(DecoderFallbackException){}
   }
   return Encoding.GetEncoding(54936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(a);
  }
  static ZipArchiveEntry Entry(ZipArchive z,string name){return z.Entries.FirstOrDefault(e=>string.Equals(e.FullName,name,StringComparison.OrdinalIgnoreCase));}
  static string ReadZip(ZipArchiveEntry e){
   if(e==null)throw new InvalidDataException("文件结构不完整。");
   if(e.Length>Limit)throw new InvalidDataException("单个章节超过大小限制。");
   using(var s=e.Open()){return Decode(ReadBounded(s,Limit,"单个章节超过大小限制。"));}
  }
  static XDocument XmlDoc(string s){
   using(var sr=new StringReader(s))
   using(var r=XmlReader.Create(sr,new XmlReaderSettings{DtdProcessing=DtdProcessing.Ignore,XmlResolver=null,MaxCharactersInDocument=Limit}))
    return XDocument.Load(r);
  }
  static string JoinPath(string opf,string href){
   href=Uri.UnescapeDataString(href.Split('#')[0].Split('?')[0]).Replace('\\','/');
   int p=opf.LastIndexOf('/'); string full=(p>=0?opf.Substring(0,p+1):"")+href;
   var parts=new List<string>();
   foreach(string s in full.Split('/')){if(s==""||s==".")continue;if(s==".."){if(parts.Count==0)throw new InvalidDataException("电子书路径无效。");parts.RemoveAt(parts.Count-1);}else parts.Add(s);}
   return string.Join("/",parts);
  }
  static string ReadEpub(string path){
   using(var z=ZipFile.OpenRead(path)){
    if(z.Entries.Count>50000)throw new InvalidDataException("电子书内部文件过多。");var entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);foreach(var item in z.Entries)if(!entries.ContainsKey(item.FullName))entries.Add(item.FullName,item);Func<string,ZipArchiveEntry> find=name=>{ZipArchiveEntry found;return name!=null&&entries.TryGetValue(name,out found)?found:null;};var cx=XmlDoc(ReadZip(find("META-INF/container.xml")));
    var root=cx.Descendants().FirstOrDefault(x=>x.Name.LocalName=="rootfile");
    if(root==null)throw new InvalidDataException("没有找到 EPUB 主文件。");
    string opf=(string)root.Attribute("full-path");var doc=XmlDoc(ReadZip(find(opf)));
    var map=new Dictionary<string,string>();
    foreach(var x in doc.Descendants().Where(x=>x.Name.LocalName=="item")){
     var id=(string)x.Attribute("id");var h=(string)x.Attribute("href");if(id!=null&&h!=null)map[id]=h;
    }
    var b=new StringBuilder();
    foreach(var x in doc.Descendants().Where(x=>x.Name.LocalName=="itemref")){
     if((string)x.Attribute("linear")=="no")continue;
     string id=(string)x.Attribute("idref"),h;
     if(id==null||!map.TryGetValue(id,out h))throw new InvalidDataException("电子书章节索引缺失或损坏。");
     var e=find(JoinPath(opf,h));if(e==null)throw new InvalidDataException("电子书章节文件缺失。");
     string t=HtmlText(ReadZip(e));if(t.Length==0)continue;
     if(b.Length+t.Length>TextCharacterLimit)throw new InvalidDataException("电子书正文过大，请分册导入。");b.Append(t).Append("\n\n");
    }
    string result=Normalize(b.ToString());if(result.Length==0)throw new InvalidDataException("没有可读取的正文，可能是图片型或受保护的电子书。");return result;
   }
  }
  static bool Block(string n){return new[]{"p","div","h1","h2","h3","h4","h5","h6","li","blockquote","section","article","tr","pre"}.Contains(n);}
  static void Walk(XNode n,StringBuilder b,int depth=0){
   if(depth>256)throw new InvalidDataException("电子书 XHTML 嵌套过深。");if(b.Length>TextCharacterLimit)throw new InvalidDataException("电子书正文过大，请分册导入。");
   var t=n as XText;if(t!=null){b.Append(Regex.Replace(t.Value,@"\s+"," "));return;}
   var e=n as XElement;if(e==null)return;string name=e.Name.LocalName.ToLowerInvariant();
   if(new[]{"head","script","style","nav","svg","rt","rp","noscript"}.Contains(name))return;
   if(name=="br"){b.Append('\n');return;}
   if(Block(name)&&b.Length>0&&b[b.Length-1]!='\n')b.Append('\n');
   if(name=="img"){string alt=(string)e.Attribute("alt");if(!string.IsNullOrWhiteSpace(alt))b.Append(alt);}
   else foreach(var c in e.Nodes())Walk(c,b,depth+1);
   if(Block(name))b.Append('\n');
  }
  public static string HtmlText(string html){
   try{
    var d=XmlDoc(html);var body=d.Descendants().FirstOrDefault(x=>x.Name.LocalName=="body")??d.Root;
    var b=new StringBuilder();Walk(body,b);return Normalize(b.ToString());
   }catch(XmlException){
    string t=Regex.Replace(html,@"(?is)<(head|script|style|nav|svg|rt|rp)\b[^>]*>.*?</\1\s*>","");
    t=Regex.Replace(t,@"(?i)<br\s*/?>|</(?:p|div|h[1-6]|li|blockquote|section|article|tr)\s*>","\n");
    t=Regex.Replace(t,@"<[^>]*>","");return Normalize(WebUtility.HtmlDecode(t));
   }
  }
  static string ReadDocx(string path){
   using(var z=ZipFile.OpenRead(path)){
    var d=XmlDoc(ReadZip(Entry(z,"word/document.xml")));
    return Normalize(string.Join("\n\n",d.Descendants().Where(x=>x.Name.LocalName=="p").Select(p=>string.Concat(p.Descendants().Where(y=>y.Name.LocalName=="t").Select(y=>y.Value)))));
   }
  }
  sealed class BigReader:IDisposable{
   public readonly Stream S; public BigReader(Stream s){S=s;}
   public int U8(){int v=S.ReadByte();if(v<0)throw new EndOfStreamException(); return v;}
   public int U16(){return U8()*256+U8();}public short I16(){return unchecked((short)U16());}
   public uint U32(){return ((uint)U8()<<24)|((uint)U8()<<16)|((uint)U8()<<8)|(uint)U8();}
   public int I32(){return unchecked((int)U32());}
   public byte[] Bytes(int n){if(n<0||n>128*1024*1024)throw new InvalidDataException("PSD 数据块过大。");var a=new byte[n];int k=0;while(k<n){int r=S.Read(a,k,n-k);if(r<=0)throw new EndOfStreamException();k+=r;}return a;}
   public string Four(){return Encoding.ASCII.GetString(Bytes(4));}
   public long Pos{get{return S.Position;}}
   public void Goto(long p){if(p<0||p>S.Length)throw new InvalidDataException("PSD 文件结构不完整。");S.Position=p;}
   public void Skip(long n){Goto(checked(Pos+n));}
   public void Dispose(){S.Dispose();}
  }
  class Layer {public int Top,Left,Divider;public bool Hidden;public string Text;}
  static string TyShText(byte[] data){
   // Photoshop TySh descriptors encode the text key as zero-length four-character ID followed by TEXT and big-endian Unicode.
   for(int i=0;i+16<data.Length;i++){
    if(data[i]!=0||data[i+1]!=0||data[i+2]!=0||(data[i+3]!=0&&data[i+3]!=4)||data[i+4]!=84||data[i+5]!=120||data[i+6]!=116||data[i+7]!=32||
       data[i+8]!=84||data[i+9]!=69||data[i+10]!=88||data[i+11]!=84)continue;
    uint count=((uint)data[i+12]<<24)|((uint)data[i+13]<<16)|((uint)data[i+14]<<8)|data[i+15];
    if(count>1000000||count*2>data.Length-i-16)continue;
    return Normalize(Encoding.BigEndianUnicode.GetString(data,i+16,(int)count*2));
   }
   return "";
  }
  static List<Layer> Layers(BigReader br,long end){
   int totalChars=0;var records=new List<Layer>();var layers=new List<Layer>();if(end-br.Pos<4)return layers;
   long len=br.U32(),layerEnd=br.Pos+len;if(len<2||layerEnd>end)return layers;
   int count=Math.Abs((int)br.I16());if(count>10000)throw new InvalidDataException("PSD 图层过多。");
   for(int n=0;n<count;n++){
    int top=br.I32(),left=br.I32();br.Skip(8);int ch=br.U16();br.Skip((long)ch*6);
    br.Skip(8);br.Skip(2);int flags=br.U8();br.Skip(1);long extra=br.U32(), eend=br.Pos+extra;if(eend>layerEnd||extra<12)throw new InvalidDataException("PSD 图层结构无效。");
    var record=new Layer{Top=top,Left=left,Hidden=(flags&2)!=0};
    br.Skip(br.U32());br.Skip(br.U32());int namelen=br.U8();br.Skip(namelen);br.Skip((4-((namelen+1)%4))%4);
    while(br.Pos+12<=eend){
     string sig=br.Four(),key=br.Four();long size=br.U32();long next=br.Pos+size;
     if((sig!="8BIM"&&sig!="8B64")||next>eend)break;
     if(!record.Hidden&&key=="TySh"&&size<=8*1024*1024){record.Text=TyShText(br.Bytes((int)size));totalChars+=record.Text.Length;if(totalChars>TextCharacterLimit)throw new InvalidDataException("PSD 文字图层正文过大。");}
     else if((key=="lsct"||key=="lsdk")&&size>=4)record.Divider=(int)br.U32();
     br.Goto(next);if((size&1)!=0&&br.Pos<eend)br.Skip(1);
    }
    br.Goto(eend);records.Add(record);
   }
   // PSD layer records are bottom-to-top. Reverse to track parent visibility.
   var hiddenGroups=new Stack<bool>();for(int i=records.Count-1;i>=0;i--){var r=records[i];bool parentHidden=hiddenGroups.Count>0&&hiddenGroups.Peek();if(r.Divider==1||r.Divider==2){hiddenGroups.Push(parentHidden||r.Hidden);continue;}if(r.Divider==3){if(hiddenGroups.Count>0)hiddenGroups.Pop();continue;}if(!r.Hidden&&!parentHidden&&!string.IsNullOrWhiteSpace(r.Text))layers.Add(r);}
   return layers;
  }
  public static ImportResult ReadPsd(string path,string lang,bool forceOcr){
   using(var br=new BigReader(File.OpenRead(path))){
    if(br.Four()!="8BPS")throw new InvalidDataException("不是有效的 Photoshop PSD 文件。");
    if(br.U16()!=1)throw new InvalidDataException("暂不支持 PSB 大型文档，请另存为 PSD。");
    br.Skip(6);int ch=br.U16(),h=br.I32(),w=br.I32(),depth=br.U16(),mode=br.U16();
    if(w<1||h<1||w>30000||h>30000||ch<1||ch>56)throw new InvalidDataException("PSD 尺寸或通道无效。");
    br.Skip(br.U32());br.Skip(br.U32());long section=br.U32(),end=br.Pos+section;
    if(end>br.S.Length)throw new InvalidDataException("PSD 文件不完整。");
    if(!forceOcr&&section>0){
     var layers=Layers(br,end);
     if(layers.Count>0){
      var lines=layers.OrderBy(x=>x.Top).ThenBy(x=>x.Left).Select(x=>x.Text);
      return new ImportResult(Normalize(string.Join("\n\n",lines)),"PSD 文字图层");
     }
    }
    br.Goto(end);
#if PORTABLE_TEST
    throw new PlatformNotSupportedException("OCR requires Windows.");
#else
    using(var bmp=ReadComposite(br,w,h,ch,depth,mode))
     return new ImportResult(OcrBitmap(bmp,lang),"PSD 图像识别");
#endif
   }
  }
#if !PORTABLE_TEST
  static void ReadExact(Stream s,byte[] b,int n){int k=0;while(k<n){int got=s.Read(b,k,n-k);if(got<=0)throw new EndOfStreamException("PSD 合并图像不完整。");k+=got;}}
  static void PackBits(byte[] src,byte[] outrow){
   int pos=0,dst=0;
   while(pos<src.Length&&dst<outrow.Length){int x=unchecked((sbyte)src[pos++]);if(x>=0){int k=x+1;if(pos+k>src.Length||dst+k>outrow.Length)throw new InvalidDataException("PSD 压缩数据损坏。");System.Buffer.BlockCopy(src,pos,outrow,dst,k);pos+=k;dst+=k;}
    else if(x!=-128){int k=1-x;if(pos>=src.Length||dst+k>outrow.Length)throw new InvalidDataException("PSD 压缩数据损坏。");byte v=src[pos++];for(int j=0;j<k;j++)outrow[dst++]=v;}
   }
   if(dst!=outrow.Length)throw new InvalidDataException("PSD 压缩图像不完整。");
  }
  static Bitmap ReadComposite(BigReader br,int w,int h,int channels,int depth,int mode){
   if(depth!=8&&depth!=16)throw new InvalidDataException("该 PSD 的图像位深暂不支持识别。请另存为 8 位 RGB PSD 或 PNG。");
   if(mode!=1&&mode!=3&&mode!=4)throw new InvalidDataException("该 PSD 色彩模式暂不支持识别。建议另存为 RGB PNG。");
   int need=mode==3?3:mode==4?4:1;if(channels<need)throw new InvalidDataException("PSD 通道数据不完整。");
   if((long)w*h>120000000)throw new InvalidDataException("PSD 合并图像过大，请导出较小的 PNG 后识别。");
   int compression=br.U16();int rowBytes=w*(depth/8);int[] lengths=null;
   if(compression==1){lengths=new int[checked(h*channels)];for(int i=0;i<lengths.Length;i++)lengths[i]=br.U16();}
   Stream input=br.S;DeflateStream def=null;
   if(compression==2||compression==3){
    if(compression==3&&depth==16)throw new InvalidDataException("16 位 ZIP 预测压缩暂不支持，请另存 8 位 RGB。");
    int z0=br.U8(),z1=br.U8();if((z0&15)!=8)throw new InvalidDataException("PSD ZIP 数据无效。");def=new DeflateStream(input,CompressionMode.Decompress,true);input=def;
   } else if(compression!=0&&compression!=1)throw new InvalidDataException("未识别的 PSD 压缩格式。");
   int step=Math.Max(1,(int)Math.Ceiling(Math.Max(Math.Max(w,h)/9500.0,Math.Sqrt((double)w*h/18000000))));
   int ow=(w+step-1)/step,oh=(h+step-1)/step;
   var planes=new byte[need][];for(int c=0;c<need;c++)planes[c]=new byte[ow*oh];var row=new byte[rowBytes];
   try{
    for(int c=0;c<need;c++)for(int y=0;y<h;y++){
     if(compression==1)PackBits(br.Bytes(lengths[c*h+y]),row);else ReadExact(input,row,rowBytes);
     if(compression==3)for(int x=1;x<rowBytes;x++)row[x]=unchecked((byte)(row[x]+row[x-1]));
     if(y%step==0)for(int x=0;x<ow;x++)planes[c][(y/step)*ow+x]=row[x*step*(depth/8)];
    }
   }finally{if(def!=null)def.Dispose();}
   var bmp=new Bitmap(ow,oh,PixelFormat.Format32bppArgb);var bd=bmp.LockBits(new Rectangle(0,0,ow,oh),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
   try{var px=new byte[ow*4];for(int y=0;y<oh;y++){for(int x=0;x<ow;x++){int i=y*ow+x,j=x*4;byte r,g,b;if(mode==1)r=g=b=planes[0][i];else if(mode==3){r=planes[0][i];g=planes[1][i];b=planes[2][i];}else{int k=planes[3][i];r=(byte)(planes[0][i]*k/255);g=(byte)(planes[1][i]*k/255);b=(byte)(planes[2][i]*k/255);}px[j]=b;px[j+1]=g;px[j+2]=r;px[j+3]=255;}Marshal.Copy(px,0,IntPtr.Add(bd.Scan0,y*bd.Stride),px.Length);}}finally{bmp.UnlockBits(bd);}
   return bmp;
  }
  static string ReadImage(string path,string lang){using(var img=Image.FromFile(path)){if(img.Width<1||img.Height<1||(long)img.Width*img.Height>120000000)throw new InvalidDataException("图片尺寸过大，请缩小后识别。");using(var bmp=new Bitmap(img)){return OcrBitmap(bmp,lang);}}}
  static T Wait<T>(IAsyncOperation<T> o){
   int i=0;while(o.Status==AsyncStatus.Started){Thread.Sleep(15);if(++i>8000){o.Cancel();throw new TimeoutException("文字识别超时。");}}
   return o.GetResults();
  }
  public static string[] OcrLanguages(){return OcrEngine.AvailableRecognizerLanguages.Select(x=>x.LanguageTag).ToArray();}
  static string OcrBitmap(Bitmap bmp,string lang){
   OcrEngine engine=null;
   if(!string.IsNullOrEmpty(lang)){engine=OcrEngine.TryCreateFromLanguage(new Language(lang));if(engine==null)throw new InvalidDataException("所选文字识别语言未安装，请在朗读设置中更换语言。");}
   if(engine==null)engine=OcrEngine.TryCreateFromUserProfileLanguages();
   if(engine==null)throw new InvalidDataException("Windows 未安装文字识别语言。请在系统设置的语言与区域安装相应语言包。");
   double scale=Math.Min(1,Math.Min((double)OcrEngine.MaxImageDimension/Math.Max(bmp.Width,bmp.Height),Math.Sqrt(18000000.0/(bmp.Width*(double)bmp.Height))));
   using(var sized=new Bitmap(Math.Max(1,(int)(bmp.Width*scale)),Math.Max(1,(int)(bmp.Height*scale)),PixelFormat.Format32bppArgb))
   using(var m=new MemoryStream())
   using(var s=new InMemoryRandomAccessStream()){
    using(var g=Graphics.FromImage(sized)){g.Clear(Color.White);g.DrawImage(bmp,new Rectangle(0,0,sized.Width,sized.Height));}
    sized.Save(m,ImageFormat.Png);
    using(var writer=new DataWriter(s.GetOutputStreamAt(0))){writer.WriteBytes(m.ToArray());Wait<uint>(writer.StoreAsync());Wait<bool>(writer.FlushAsync());writer.DetachStream();}
    s.Seek(0);
    var decoder=Wait<BitmapDecoder>(BitmapDecoder.CreateAsync(s));
    using(var sb=Wait<SoftwareBitmap>(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied))){
     var result=Wait<OcrResult>(engine.RecognizeAsync(sb));string text=Normalize(string.Join("\n",result.Lines.Select(x=>Regex.Replace(x.Text,@"(?<=[\u3400-\u9fff\u3040-\u30ff])[ \t]+(?=[\u3400-\u9fff\u3040-\u30ff])",""))));
     if(text.Length==0)throw new InvalidDataException("没有识别到文字，请检查图片清晰度或识别语言。");return text;
    }
   }
  }
#endif
 }
}


