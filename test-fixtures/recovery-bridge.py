import base64,json,sys,pathlib,time,io,wave,re,os
root=pathlib.Path(__file__).resolve().parent
def wav():
    f=io.BytesIO()
    with wave.open(f,'wb') as w:
        w.setparams((1,2,24000,0,'NONE','not compressed'))
        w.writeframes(b'\0\0'*60000)
    return base64.b64encode(f.getvalue()).decode('ascii')
payload=json.dumps({'wav':wav(),'words':[]})
print('READY',flush=True)
for line in sys.stdin:
    req=json.loads(line);t=base64.b64decode(req['text']).decode('utf8');n=re.search(r'(\d{4})',t)
    n=n.group(1) if n else '-'
    with open(root/'requests.log','a',encoding='utf8') as f: f.write(f'{time.time()} {os.getpid()} {n}\n')
    time.sleep(.02)
    if n in ('0000','0040'):
        for i in range(2):
            try:
                with open(root/f'failed-{n}-{i}','x'):pass
                print(json.dumps({'error':'network unreachable'}),flush=True);break
            except FileExistsError:pass
        else:print(payload,flush=True)
    else:print(payload,flush=True)
