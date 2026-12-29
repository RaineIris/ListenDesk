using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace ListenDesk{
 // Plays the PCM returned by an explicit TTS engine, without storing document audio on disk.
 sealed class PcmPlayer:IDisposable{
  [StructLayout(LayoutKind.Sequential,Pack=2)]struct Format{public ushort format,channels;public uint samplesPerSec,avgBytesPerSec;public ushort blockAlign,bitsPerSample,cbSize;}
  [StructLayout(LayoutKind.Sequential)]struct Header{public IntPtr data;public uint bufferLength,bytesRecorded;public UIntPtr user;public uint flags,loops;public IntPtr next;public UIntPtr reserved;}
  [DllImport("winmm.dll")]static extern uint waveOutOpen(out IntPtr device,uint id,ref Format f,IntPtr cb,IntPtr inst,uint flags);
  [DllImport("winmm.dll")]static extern uint waveOutPrepareHeader(IntPtr d,IntPtr h,uint size);
  [DllImport("winmm.dll")]static extern uint waveOutWrite(IntPtr d,IntPtr h,uint size);
  [DllImport("winmm.dll")]static extern uint waveOutUnprepareHeader(IntPtr d,IntPtr h,uint size);
  [DllImport("winmm.dll")]static extern uint waveOutPause(IntPtr d);
  [DllImport("winmm.dll")]static extern uint waveOutRestart(IntPtr d);
  [DllImport("winmm.dll")]static extern uint waveOutReset(IntPtr d);
  [DllImport("winmm.dll")]static extern uint waveOutClose(IntPtr d);
  [StructLayout(LayoutKind.Explicit, Size=12)]struct PlaybackPosition{[FieldOffset(0)]public uint Type;[FieldOffset(4)]public uint Value;}
  [DllImport("winmm.dll")]static extern uint waveOutGetPosition(IntPtr d,ref PlaybackPosition pos,uint size);
  class BufferBlock{public IntPtr Header,Data;public int Length;}
  readonly List<BufferBlock> buffers=new List<BufferBlock>();readonly DispatcherTimer timer;
  IntPtr device;byte[] pcm;int cursor,chunkSize,playedCompleted,startByte;double positionOrigin;double lastReported=-1;Format fmt;bool playing,disposed;uint headerSize=(uint)Marshal.SizeOf(typeof(Header));
  public double Volume=1.0;public event EventHandler Ended;public event Action<string> Failed;public event Action<double> Progress;public event Action<double> PositionChanged;
  public PcmPlayer(){timer=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(25)};timer.Tick+=(s,e)=>Pump();}
  static void Check(uint r){if(r!=0)throw new InvalidOperationException("Windows 音频设备错误："+r);}
  public void Open(byte[] wav,double seekSeconds=0){
   if(wav==null||wav.Length<44||Encoding.ASCII.GetString(wav,0,4)!="RIFF"||Encoding.ASCII.GetString(wav,8,4)!="WAVE")throw new InvalidOperationException("返回的音频不是 PCM WAVE。");
   bool hasFmt=false;Format nextFormat=new Format();int dataOffset=-1,dataSize=0;
   for(int i=12;i+8<=wav.Length;){string tag=Encoding.ASCII.GetString(wav,i,4);int n=BitConverter.ToInt32(wav,i+4);if(n<0||i+8L+n>wav.Length)throw new InvalidOperationException("音频数据不完整。");
    if(tag=="fmt "&&n>=16){nextFormat=new Format{format=BitConverter.ToUInt16(wav,i+8),channels=BitConverter.ToUInt16(wav,i+10),samplesPerSec=BitConverter.ToUInt32(wav,i+12),avgBytesPerSec=BitConverter.ToUInt32(wav,i+16),blockAlign=BitConverter.ToUInt16(wav,i+20),bitsPerSample=BitConverter.ToUInt16(wav,i+22),cbSize=0};hasFmt=true;}
    if(tag=="data"){dataOffset=i+8;dataSize=n;break;}i+=8+n+(n&1);
   }
   if(!hasFmt||dataOffset<0||dataSize<2||(dataSize&1)!=0||nextFormat.samplesPerSec<8000||nextFormat.samplesPerSec>96000||nextFormat.avgBytesPerSec!=nextFormat.samplesPerSec*2||nextFormat.bitsPerSample!=16||nextFormat.format!=1||nextFormat.channels!=1||nextFormat.blockAlign!=2)throw new InvalidOperationException("不支持此语音格式。");
   bool reuse=device!=IntPtr.Zero&&fmt.samplesPerSec==nextFormat.samplesPerSec&&fmt.channels==nextFormat.channels&&fmt.bitsPerSample==nextFormat.bitsPerSample;
   if(reuse){timer.Stop();playing=false;Check(waveOutReset(device));foreach(var block in buffers){waveOutUnprepareHeader(device,block.Header,headerSize);Marshal.FreeHGlobal(block.Header);Marshal.FreeHGlobal(block.Data);}buffers.Clear();}else Close();fmt=nextFormat;
   pcm=new byte[dataSize];System.Buffer.BlockCopy(wav,dataOffset,pcm,0,dataSize);startByte=(int)Math.Max(0,Math.Min(dataSize-2,Math.Floor(Math.Max(0,seekSeconds)*fmt.avgBytesPerSec/2)*2));cursor=startByte;playedCompleted=startByte;lastReported=-1;chunkSize=Math.Max(2,((int)fmt.avgBytesPerSec/12)&~1);
   if(!reuse)Check(waveOutOpen(out device,0xffffffff,ref fmt,IntPtr.Zero,IntPtr.Zero,0));positionOrigin=DeviceBytes();
  }
  double DeviceBytes(){try{var pos=new PlaybackPosition{Type=4};if(waveOutGetPosition(device,ref pos,12)==0){if(pos.Type==4)return pos.Value;if(pos.Type==2)return (double)pos.Value*fmt.blockAlign;if(pos.Type==1)return (double)pos.Value*fmt.avgBytesPerSec/1000.0;}}catch{}return 0;}
  public void ClearHandlers(){Ended=null;Failed=null;Progress=null;PositionChanged=null;}
  public double PlayedFraction{get{
   if(device==IntPtr.Zero||pcm==null||pcm.Length==0)return 0;
   double bytes=startByte+Math.Max(0,DeviceBytes()-positionOrigin);
   return Math.Max(0,Math.Min(1,Math.Max(playedCompleted,Math.Min(bytes,cursor))/pcm.Length));
  }}
  public double DurationSeconds{get{return pcm==null||fmt.avgBytesPerSec==0?0:pcm.Length/(double)fmt.avgBytesPerSec;}}
  public double PositionSeconds{get{return pcm==null||fmt.avgBytesPerSec==0?0:PlayedFraction*pcm.Length/fmt.avgBytesPerSec;}}
  void ReportProgress(double value,bool force=false){if(Progress!=null&&(force||lastReported<0||Math.Abs(lastReported-value)>=0.006)){lastReported=value;Progress(value);}}
  public void Play(){if(device==IntPtr.Zero)return;Check(waveOutRestart(device));playing=true;Pump();timer.Start();}
  public void Pause(){if(device==IntPtr.Zero)return;Check(waveOutPause(device));playing=false;timer.Stop();}
  void Pump(){
   if(!playing||device==IntPtr.Zero||disposed)return;
   try{
    for(int i=buffers.Count-1;i>=0;i--){var b=buffers[i];var h=(Header)Marshal.PtrToStructure(b.Header,typeof(Header));if((h.flags&1)!=0){playedCompleted+=b.Length;Check(waveOutUnprepareHeader(device,b.Header,headerSize));Marshal.FreeHGlobal(b.Header);Marshal.FreeHGlobal(b.Data);buffers.RemoveAt(i);}}
    while(buffers.Count<3&&cursor<pcm.Length){
     int n=Math.Min(chunkSize,pcm.Length-cursor)&~1;if(n==0){cursor=pcm.Length;break;}var a=new byte[n];double vol=Math.Max(0,Math.Min(1,Volume));
     if(vol==1)System.Buffer.BlockCopy(pcm,cursor,a,0,n);
     else for(int j=0;j<n;j+=2){short sample=BitConverter.ToInt16(pcm,cursor+j);short x=(short)Math.Round(sample*vol);a[j]=(byte)x;a[j+1]=(byte)(x>>8);}
     var block=new BufferBlock{Data=Marshal.AllocHGlobal(n),Header=Marshal.AllocHGlobal((int)headerSize),Length=n};Marshal.Copy(a,0,block.Data,n);var h=new Header{data=block.Data,bufferLength=(uint)n};Marshal.StructureToPtr(h,block.Header,false);
     uint prep=waveOutPrepareHeader(device,block.Header,headerSize);if(prep!=0){Marshal.FreeHGlobal(block.Header);Marshal.FreeHGlobal(block.Data);Check(prep);}
     uint sent=waveOutWrite(device,block.Header,headerSize);if(sent!=0){waveOutUnprepareHeader(device,block.Header,headerSize);Marshal.FreeHGlobal(block.Header);Marshal.FreeHGlobal(block.Data);Check(sent);}
     buffers.Add(block);cursor+=n;
    }
    if(PositionChanged!=null)PositionChanged(PositionSeconds);
    if(cursor>=pcm.Length&&buffers.Count==0){ReportProgress(1,true);timer.Stop();playing=false;if(Ended!=null)Ended(this,EventArgs.Empty);}else ReportProgress(PlayedFraction);
   }catch(Exception ex){timer.Stop();playing=false;if(Failed!=null)Failed(ex.Message);}
  }
  public void Close(){timer.Stop();playing=false;if(device!=IntPtr.Zero){waveOutReset(device);foreach(var b in buffers){waveOutUnprepareHeader(device,b.Header,headerSize);Marshal.FreeHGlobal(b.Header);Marshal.FreeHGlobal(b.Data);}buffers.Clear();waveOutClose(device);device=IntPtr.Zero;}pcm=null;cursor=0;startByte=0;playedCompleted=0;lastReported=-1;}
  public void Dispose(){Close();disposed=true;}
 }
}

