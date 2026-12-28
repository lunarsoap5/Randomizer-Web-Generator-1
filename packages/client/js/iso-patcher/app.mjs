import {downloadWorker, registerDownload} from './download.mjs';
import {requestResolvedData} from './iso-data.mjs';
import {loadCatalog, selectRelease} from './assets.mjs';
import {ROOT, JOB, MIB, exclusive, preflight, listJobs, removeKnownJobs, quotaMessage, storageAccessMessage, requireLocalSupport} from './storage.mjs';

const $=id=>document.getElementById(id);
const iso=$('iso_in'),patch=$('patch_btn'),status=$('patch_status'),label=$('patch_status_text'),bar=$('patch_progress'),percent=$('patch_progress_text'),error=$('patch_error');
if(!iso||!patch||!status||!label||!bar||!error)throw Error('Production ISO patcher requires existing seed page controls.');
patch.textContent='Generate ISO';
patch.type='button';
const help=document.createElement('p');
help.textContent='Select a supported vanilla US GameCube ISO. Your game file stays on this device. Download starts automatically; keep this page open until local delivery ends. Framework build: the seed bytes are placeholders and item mappings are not yet implemented. The resulting ISO is for testing, not confirmed playable.';
iso.closest('#isopatch')?.prepend(help);
label.setAttribute('role','status');
bar.setAttribute('aria-label','ISO generation progress');
error.setAttribute('role','alert');
const actions=document.createElement('div');actions.id='iso_recovery_actions';error.after(actions);
function button(parent,id,text){
 const b=document.createElement('button');b.type='button';b.id=id;b.textContent=text;
 b.className='primaryButton';b.style.margin='8px 8px 0 0';parent.append(b);return b;
}
const retry=button(actions,'iso_retry','Retry automatic download');
const download=button(actions,'iso_manual','Manual download');
const release=button(actions,'iso_release','Discard local output');
const cancel=button(actions,'iso_cancel','Cancel delivery');
const info=document.createElement('p');info.id='iso_delivery_info';info.setAttribute('role','status');actions.before(info);
const advanced=document.createElement('details');advanced.id='iso_storage_recovery';advanced.style.marginTop='12px';actions.after(advanced);
const summary=document.createElement('summary');summary.textContent='Advanced: Local storage recovery';advanced.append(summary);
const storageHelp=document.createElement('p');
storageHelp.textContent='Use this only if a previous generation was interrupted. Review abandoned jobs before removing them.';
advanced.append(storageHelp);
const manage=button(advanced,'iso_manage','Manage local storage');
let delivering=false,launching=false,manual=false,delivered=false,outputBytes=0;
let worker=null,jobId=0,busy=false,output=null,url=null,expectedHash='',expectedFrameHash='',jobName='',jobRelease='',selectedReleaseHash='';
let cancelPending=false,managing=false;
// Explicit display override also works on pages whose button CSS sets display.
function visible(el,show){el.hidden=!show;el.style.display=show?'':'none';}
function controls(){
 const retained=!!jobName,blocked=busy||delivering;
 const recoverable=retained&&!!worker&&!blocked;
 iso.disabled=blocked||retained;patch.disabled=blocked||retained||!iso.files.length||!$('inputJsonData');
 const mayDownload=recoverable&&!delivered&&outputBytes>0;
 const mayRetry=mayDownload&&!manual;
 visible(retry,mayRetry);retry.disabled=!mayRetry;
 visible(download,mayDownload);download.disabled=!mayDownload;
 visible(release,recoverable);release.disabled=!recoverable;
 release.textContent=manual?'Release local output':delivered?'Retry local cleanup':'Discard local output';
 visible(cancel,delivering&&!cancelPending);cancel.disabled=!delivering||cancelPending;
 visible(actions,mayRetry||mayDownload||recoverable||(delivering&&!cancelPending));
 // Only abandoned jobs are managed here. Never touch current output or jobs
 // in other tabs (the existing Web Lock and confirmation remain authoritative).
 const mayManage=!blocked&&!retained;
 if(!mayManage&&!managing)advanced.open=false;
 visible(advanced,mayManage||managing);manage.disabled=!mayManage;
 visible(info,!!info.textContent);
}
function progress(text,done,total){
 status.hidden=false;status.style.display='block';label.textContent=text;
 if(Number.isFinite(total)&&total>0&&Number.isFinite(done)){bar.max=total;bar.value=Math.max(0,Math.min(done,total));if(percent)percent.textContent=' '+Math.round(bar.value/total*100)+'%';}
 else{bar.removeAttribute('value');if(percent)percent.textContent='';}
}
function clearError(){error.textContent='';error.style.display='none';}
function fail(message){
 error.style.display='block';
 if(delivered)info.textContent='ISO bytes delivered to the browser. Retry local cleanup below.';
 else if(!manual)info.textContent='';
 error.textContent=quotaMessage(message)??storageAccessMessage(message)??(message?.message||String(message));
 progress(delivered?'Download delivered; local cleanup failed':manual?'Manual download recovery':jobName&&outputBytes?'Download interrupted':jobName?'Output verification failed':'Generation stopped',0,1);
 busy=false;cancelPending=false;managing=false;controls();
}
function clearOutput(){if(url)URL.revokeObjectURL(url);url=null;output=null;}
function stopWorker(){worker?.terminate();worker=null;}
function workerStopped(){delivering=false;launching=false;cancelPending=false;manual=false;delivered=false;info.textContent='';clearOutput();outputBytes=0;stopWorker();jobName='';expectedHash='';expectedFrameHash='';jobRelease='';selectedReleaseHash='';fail('ISO worker stopped. Open Advanced: Local storage recovery, then Manage local storage to inspect or remove its abandoned job before retrying.');}
function init(){
 stopWorker();
 worker=new Worker(new URL('./worker.mjs',import.meta.url),{type:'module'});
 const current=worker;
 worker.onerror=()=>{if(worker===current)workerStopped();};
 worker.onmessageerror=()=>{if(worker===current)workerStopped();};
 worker.onmessage=async({data})=>{
  if(worker!==current||data.id!==jobId)return;
  if(data.status){progress(data.status);return;}
  if(data.progress){const p=data.progress;progress(p.phase+': '+p.target,p.done,p.total);return;}
  if(data.deliveryProgress){launching=false;if(!cancelPending)progress('Delivering ISO locally',data.deliveryProgress.done,data.deliveryProgress.total);return;}
  if(data.deliveryError){delivering=false;launching=false;cancelPending=false;fail(data.deliveryError+' Retry automatic delivery or use manual download.');return;}
  if(data.deliveryComplete){delivering=false;launching=false;cancelPending=false;delivered=true;info.textContent='ISO bytes delivered to the browser. Cleaning up local storage.';progress('ISO bytes delivered; removing local output');controls();return;}
  if(data.error){
   // A failed release retains the lock and published session so it can be retried.
   if(!jobName)stopWorker();
   delivering=false;launching=false;cancelPending=false;fail(data.error);return;
  }
  if(data.result){
   try{
    if(!JOB.test(data.jobName))throw Error('Invalid published job');
    jobName=data.jobName;
    if(data.result.releaseId!==jobRelease||data.result.inputFrameSha256!==expectedFrameHash||data.result.inputSeedSha256!==expectedHash||data.result.seed?.sha256!==expectedHash)
     throw Error('Final seed or patch release verification mismatch; release output.');
    const root=await navigator.storage.getDirectory(),parent=await root.getDirectoryHandle(ROOT);
    const dir=await parent.getDirectoryHandle(jobName);
    const file=await (await dir.getFileHandle('out.iso')).getFile();
    if(worker!==current||data.id!==jobId)return;
    if(file.size!==data.result.bytes)throw Error('Published ISO size mismatch');
    outputBytes=file.size;manual=false;delivered=false;
    info.textContent='ISO verified. Preparing automatic download.';controls();
    progress('ISO ready; starting automatic download');await startDownload();
   }catch(e){if(worker!==current||data.id!==jobId)return;if(!jobName)workerStopped();else fail(e);}
   return;
  }
  if(data.released){const wasDelivered=delivered,wasManual=manual;delivering=false;launching=false;cancelPending=false;manual=false;delivered=false;outputBytes=0;clearOutput();outputBytes=0;stopWorker();jobName='';expectedHash='';expectedFrameHash='';jobRelease='';selectedReleaseHash='';busy=false;clearError();info.textContent=wasDelivered||wasManual?'Local output released. Check your browser Downloads panel to confirm the ISO was saved.':'Local output discarded.';progress('Ready',1,1);controls();return;}
  workerStopped();
 };
}
iso.addEventListener('change',controls);
patch.addEventListener('click',async()=>{
 if(patch.disabled||busy||jobName||!iso.files.length)return;busy=true;info.textContent='';controls();clearError();
 try{
  await requireLocalSupport();
  const file=iso.files[0];
  progress('Checking ISO revision and local storage');
  const selected=await selectRelease(file,await loadCatalog());
  jobRelease=selected.id;selectedReleaseHash=selected.sha256;
  await exclusive(navigator.locks,()=>preflight(navigator.storage,file.size));
  const match=location.pathname.match(/^\/s\/([A-Za-z0-9_-]+)$/);
  if(!match||!$('inputJsonData'))throw Error('Open a completed seed page.');
  const shared=window.tpr.shared;
  const fcSettings=shared.genFcSettingsString(true,selected.region);
  progress('Requesting ISO patch data');
  const input=await requestResolvedData(shared.fetch,match[1],fcSettings);
  expectedHash=input.seedSha256;expectedFrameHash=input.frameSha256;
  init();progress('Starting local generation');
  worker.postMessage({id:++jobId,command:'generate',releaseId:jobRelease,releaseSha256:selectedReleaseHash,file,...input},[input.frame.buffer]);
 }catch(e){stopWorker();fail(e);}
});
// A scoped navigation receives Content-Disposition from the local service worker.
// No download attribute: it could bypass navigation interception on some browsers.
// A network miss gets HTTP 204, so the seed page is not replaced.
async function startDownload(){
 if(!jobName||!worker||manual||delivered||delivering||!outputBytes)return;
 busy=true;controls();clearError();progress('Preparing local download');
 const current=worker;let id=null,posted=false;
 try{
  const registration=await downloadWorker();
  if(worker!==current)return;
  if(!worker||!jobName)throw Error('Output unavailable');
  const channel=new MessageChannel();
  id=++jobId;delivering=true;controls();
  worker.postMessage({command:'deliver',id,port:channel.port1},[channel.port1]);posted=true;
  const target=await registerDownload(registration,channel.port2,'TPRandomizer-'+jobRelease+'.iso',outputBytes);
  if(worker!==current||!delivering||jobId!==id||cancelPending)return;
  // Only suspend the unload guard while initiating the local navigation.
  // Once streaming starts the guard resumes; no timer ever deletes output.
  launching=true;progress('Waiting for browser download');
  const a=document.createElement('a');a.href=target.href;a.rel='noreferrer';document.body.append(a);a.click();a.remove();
  setTimeout(()=>{if(jobId===id)launching=false;},2000);
 }catch(e){
  if(worker!==current||(id!==null&&jobId!==id)||(posted&&!delivering))return;
  launching=false;
  if(posted&&delivering&&worker){if(!cancelPending){cancelPending=true;controls();worker.postMessage({command:'cancel-delivery',id});progress('Stopping failed delivery');}}
  else {delivering=false;fail((e?.message||String(e))+' Use Retry automatic download or Manual download.');}
 }
}
retry.addEventListener('click',()=>{if(!busy)void startDownload();});
cancel.addEventListener('click',()=>{
 if(!delivering||!worker||cancelPending)return;launching=false;cancelPending=true;controls();progress('Canceling delivery');
 worker.postMessage({command:'cancel-delivery',id:jobId});
});
download.addEventListener('click',async()=>{
 if(busy||delivering||!jobName||!worker||delivered||!outputBytes)return;
 const current=worker;
 busy=true;controls();clearError();
 try{
  const root=await navigator.storage.getDirectory(),parent=await root.getDirectoryHandle(ROOT);
  const dir=await parent.getDirectoryHandle(jobName);
  const file=await (await dir.getFileHandle('out.iso')).getFile();
  if(worker!==current)return;
  output=file;
  if(output.size!==outputBytes)throw Error('Published ISO size mismatch');
  if(!url)url=URL.createObjectURL(output);
  manual=true;
  const a=document.createElement('a');a.href=url;a.download='TPRandomizer-'+jobRelease+'.iso';document.body.append(a);a.click();a.remove();
  info.textContent='Wait for your browser download to finish, then release local output.';
  progress('Manual download requested');
  busy=false;controls();
 }catch(e){if(worker===current)fail(e);}
});
release.addEventListener('click',()=>{
 if(busy||delivering||!jobName||!worker||!confirm(manual?'Has the download finished? This removes the local output.':delivered?'Retry removing the delivered local output?':'Discard the generated local ISO?'))return;
 clearOutput();busy=true;controls();clearError();progress('Releasing local output');
 worker.postMessage({id:++jobId,command:'release'});
});
manage.addEventListener('click',async()=>{
 if(busy||delivering||jobName)return;busy=true;managing=true;controls();clearError();
 try{
  await requireLocalSupport();
  await exclusive(navigator.locks,async()=>{
   const jobs=await listJobs(navigator.storage);
   if(!jobs.length){info.textContent='No previous production ISO jobs remain.';return;}
   const known=jobs.filter(j=>!j.unknown);
   const size=known.reduce((n,j)=>n+j.bytes,0);
   const detail=known.map(j=>j.name+' · '+Math.ceil(j.bytes/MIB)+' MiB').join('\n');
   if(known.length&&confirm('Remove '+known.length+' abandoned local job(s), approximately '+Math.ceil(size/MIB)+' MiB?\nThis may include an ISO that has not been downloaded.\n\n'+detail)){
    await removeKnownJobs(navigator.storage,known.map(j=>j.name));
    info.textContent='Removed '+known.length+' previous job(s).';
   }else info.textContent='No jobs removed.';
   if(jobs.some(j=>j.unknown))info.textContent+=' Unrecognized job contents were not removed; inspect them manually.';
  });
  progress('Ready',1,1);busy=false;managing=false;controls();
 }catch(e){fail(e);}
});
window.addEventListener('beforeunload',e=>{if(!launching&&(busy||jobName)){e.preventDefault();e.returnValue='';}});
clearError();controls();
