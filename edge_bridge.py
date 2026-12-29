import sys,pathlib,asyncio,json,base64,io,wave
root=pathlib.Path(__file__).resolve().parent;sys.path.insert(0,str(root/'deps'))
import edge_tts,miniaudio
async def run(req):
 text=base64.b64decode(req['text']).decode('utf8');voice=req['voice'];raw=bytearray();words=[]
 async for event in edge_tts.Communicate(text,voice,boundary='WordBoundary').stream():
  if event['type']=='audio':raw.extend(event['data'])
  elif event['type']=='WordBoundary':words.append([event['text'],event['offset']/10000000,(event['offset']+event['duration'])/10000000])
 if not raw:raise RuntimeError('没有返回音频')
 audio=miniaudio.decode(bytes(raw),nchannels=1,sample_rate=24000,output_format=miniaudio.SampleFormat.SIGNED16)
 f=io.BytesIO()
 with wave.open(f,'wb') as w:w.setparams((1,2,24000,0,'NONE','not compressed'));w.writeframes(audio.samples.tobytes())
 return {'wav':base64.b64encode(f.getvalue()).decode('ascii'),'words':words}
sys.stdout.buffer.write(b'READY\n');sys.stdout.buffer.flush()
for line in sys.stdin.buffer:
 try:
  request=json.loads(line);result=asyncio.run(asyncio.wait_for(run(request),timeout=11))
 except Exception as e:result={'error':str(e) or type(e).__name__}
 sys.stdout.buffer.write(json.dumps(result,ensure_ascii=True,separators=(',',':')).encode('ascii')+b'\n');sys.stdout.buffer.flush()
