/* An isolated, non-caching download-only Service Worker. No fetch() calls.
 * The only capability is a fresh random token mapped to a MessagePort. */
'use strict';
const CHUNK=1024*1024, IDLE=120000, MAX=1459978240;
const scope=new URL(self.registration.scope);
const tickets=new Map();
const validToken=t=>typeof t==='string'&&/^[a-f0-9]{32}$/.test(t);
const validName=n=>typeof n==='string'&&/^TPRandomizer-[A-Za-z0-9_-]{1,40}\.iso$/.test(n);
function end(ticket,ok,reason){
 if(ticket.ended)return;ticket.ended=true;clearTimeout(ticket.timer);tickets.delete(ticket.token);
 try{ticket.port.postMessage({type:ok?'finish':'cancel',reason});}catch{}
 ticket.pending?.reject(new Error(reason||'Download ended'));
 ticket.pending=null;
 if(!ok)try{ticket.controller?.error(new Error(reason||'Download canceled'));}catch{}
 ticket.port.close();ticket.resolve();
}
self.addEventListener('message',event=>{
 const m=event.data,source=event.source;
 if(m?.type!=='register'||!event.ports?.[0]||!event.ports?.[1])return;
 const [port,ack]=event.ports;
 const refuse=()=>{try{port.postMessage({type:'cancel'});ack.postMessage({ok:false});}finally{port.close();ack.close();}};
 if(!source||source.type!=='window'||new URL(source.url).origin!==scope.origin||
    !/^\/s\/[A-Za-z0-9_-]+$/.test(new URL(source.url).pathname)||
    !validToken(m.token)||!validName(m.filename)||!Number.isSafeInteger(m.bytes)||m.bytes<1||m.bytes>MAX||tickets.has(m.token)){
  refuse();return;
 }
 const ticket={token:m.token,port,filename:m.filename,bytes:m.bytes,offset:0,started:false,ended:false,pending:null};
 const life=new Promise(resolve=>{ticket.resolve=resolve;});
 // Keep the one-time capability alive between registration and navigation.
 event.waitUntil(life);
 tickets.set(ticket.token,ticket);
 ticket.timer=setTimeout(()=>end(ticket,false,'Download request expired'),IDLE);
 port.onmessage=({data:d})=>{
  if(ticket.ended)return;
  const p=ticket.pending;
  if(d?.type!=='chunk'||!p||d.offset!==p.offset||!(d.chunk instanceof Uint8Array)||d.chunk.byteLength!==p.length){
   end(ticket,false,'Invalid or interrupted download chunk');return;
  }
  ticket.pending=null;p.resolve(d.chunk);
 };
 port.onmessageerror=()=>end(ticket,false,'Invalid download message');
 port.start?.();
 ack.postMessage({ok:true,token:m.token});ack.close();
});
self.addEventListener('fetch',event=>{
 const url=new URL(event.request.url);
 if(url.origin!==scope.origin||!url.pathname.startsWith(scope.pathname))return;
 // The scope serves only single-use navigation downloads. Never proxy a request.
 const token=url.pathname.slice(scope.pathname.length),t=tickets.get(token);
 if(event.request.method!=='GET'||event.request.mode!=='navigate'||url.search||!validToken(token)||!t||t.started||t.ended||event.request.headers.get('range')){
  event.respondWith(new Response(null,{status:204,headers:{'Cache-Control':'no-store'}}));return;
 }
 t.started=true;clearTimeout(t.timer);
 const stream=new ReadableStream({
  start(controller){t.controller=controller;},
  async pull(controller){
   try{
    if(t.ended)throw Error('Download ended');
    clearTimeout(t.timer);
    const offset=t.offset,length=Math.min(CHUNK,t.bytes-offset);
    const chunk=await new Promise((resolve,reject)=>{
     t.pending={offset,length,resolve,reject};
     t.timer=setTimeout(()=>end(t,false,'Download read timed out'),IDLE);
     try{t.port.postMessage({type:'read',offset,length});}catch(e){end(t,false,String(e));}
    });
    clearTimeout(t.timer);
    if(t.ended)throw Error('Download canceled');
    t.offset+=chunk.byteLength;controller.enqueue(chunk);
    if(t.offset===t.bytes){
     controller.close();
     // Every byte has been copied OUT of OPFS. Disk-save success is a browser UI concern.
     end(t,true);
    }else t.timer=setTimeout(()=>end(t,false,'Download consumer stalled'),IDLE);
   }catch(e){end(t,false,String(e));try{controller.error(e);}catch{}}
  },
  cancel(){end(t,false,'Browser canceled download');}
 },{highWaterMark:0});
 event.respondWith(new Response(stream,{headers:{
  'Content-Type':'application/octet-stream','Content-Disposition':'attachment; filename="'+t.filename+'"',
  'Content-Length':String(t.bytes),'Cache-Control':'no-store','X-Content-Type-Options':'nosniff',
  'Referrer-Policy':'no-referrer','Cross-Origin-Resource-Policy':'same-origin'
 }}));
});
