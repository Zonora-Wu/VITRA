import subprocess,json,sys,pathlib,os
p=subprocess.Popen([str(pathlib.Path.home()/'.local/bin/uvx.exe'),'mcp-for-blender'],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,text=True,encoding='utf8',env=dict(os.environ,BLENDER_HOST='127.0.0.1'))
def send(method,params,id=None):
    msg=dict(jsonrpc='2.0',method=method,params=params)
    if id:msg['id']=id
    p.stdin.write(json.dumps(msg)+'\n')
    p.stdin.flush()
    if id:
        for l in p.stdout:
            r=json.loads(l)
            if r.get('id')==id:return r['result']
try:
    send('initialize',dict(protocolVersion='2024-11-05',capabilities={},clientInfo=dict(name='VITRA',version='1')),1)
    send('notifications/initialized',{})
    tools=send('tools/list',{},2)['tools']
    if len(sys.argv)==1:
        print([t['name'] for t in tools])
        for t in tools:
            if 'code' in t['name']:print(t['inputSchema'])
    else:
        print(send('tools/call',dict(name='execute_blender_code',arguments={'code':sys.argv[1]}),3)['content'][0]['text'][-1300:])
finally:
    p.terminate()
