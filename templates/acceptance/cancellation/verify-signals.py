from pathlib import Path
import subprocess as S, json, os, signal, threading, queue, sys
root=Path.cwd(); app=root/'generated/bin/Release/net11.0/Generated.dll'
module=root/'signal-fixture/bin/Release/net11.0/SignalModule.dll'
work=root/'signal-results';work.mkdir(); empty=work/'empty';empty.mkdir()
responses=work/'responses.json'
responses.write_text(json.dumps([{'Structured':True,'Response':json.dumps({'recognized':True,'goal':'Synthetic operation.'})},{'Structured':True,'Response':json.dumps({'suitableCandidates':['signal']})}]))
for signum in (signal.SIGINT,signal.SIGTERM):
 p=S.Popen([sys.argv[1],str(app),'--DefinitionsDirectory',str(empty),'--OfflineResponses',str(responses),'--Input','Synthetic operation.','--TrustedModulePaths:0',str(module),'--AllowedCapabilities:0','signal'],cwd=work,stdout=S.PIPE,stderr=S.STDOUT,text=True,bufsize=1)
 q=queue.Queue(); lines=[]
 def collect():
  for line in p.stdout:
   lines.append(line);q.put(line.strip())
  q.put(None)
 t=threading.Thread(target=collect,daemon=True);t.start()
 try:
  while True:
   line=q.get(timeout=15)
   assert line is not None, 'host terminated before deterministic gate'
   if line=='CLI_GATE_ENTERED':break
  p.send_signal(signum)
  code=p.wait(timeout=15)
  t.join(timeout=5);assert not t.is_alive()
  text=''.join(lines)
  assert code==130, (signum,code,text)
  assert text.count('CLI_GATE_ENTERED')==1
  assert text.count('CLI_FIXTURE_DISPOSED')==1
  assert 'RESULT=ProcessingCancelled' in text and 'MODEL_FIXTURE_CALLS=2' in text and '\nOUTPUT=' not in text
  print(f'CLI_{signum.name}=PASS exit={code} calls=2 dispose=1')
 finally:
  if p.poll() is None:p.kill();p.wait(timeout=5)
  (work/(signum.name+'.log')).write_text(''.join(lines))
