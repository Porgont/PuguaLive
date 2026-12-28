import { Stage, listen } from './stage.mjs';

const parts=new URLSearchParams(location.search).get('parts');
const stage=new Stage(document.getElementById('overlay'),{parts,audio:true});
// Only editor previews contain demo content. Retain the last real frame on reconnect.
let pulse='',version=0,seen=0,ack,latest=0;
function confirmSync(){
  if(!pulse||ack)return;
  // Confirm rendering only after stage.set/receive succeeded. Reuse the
  // service clock for heartbeats instead of polling from each browser source.
  ack=setTimeout(()=>{
    ack=0;latest=Date.now();
    const body=JSON.stringify({token:pulse,version,seen,w:innerWidth,h:innerHeight});
    fetch('./api/output/pulse',{method:'POST',headers:{'Content-Type':'application/json'},body}).catch(()=>{});
  },Math.max(0,1500-(Date.now()-latest)));
}
listen('viewer',(event,value)=>{
  if(event==='snapshot'||event==='config'){
    const logo=value.config.imageSlots?.logo;
    document.querySelector('link[rel="icon"]').href=logo?'./media/'+logo:'./art/pugua.png';
    stage.set(value.config,false);
  }
  stage.receive(event,value);
  if(event==='snapshot'){pulse=value.pulse;seen=0}
  if(event==='config'||event==='snapshot')version=value.version;
  seen++;
  if(event==='clock'||event==='config'||event==='snapshot')confirmSync();
},null,parts===null?{monitor:1}:{monitor:1,parts});
window.addEventListener('resize',confirmSync);
