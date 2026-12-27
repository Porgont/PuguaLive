// The desktop and external extensions use the same validation, batching,
// local HTTP receiver and retry behavior in worker.js.
importScripts('worker.js');
chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
  if(sender.id!==chrome.runtime.id||sender.frameId!==0||!sender.tab)return;
  if(msg.type==='bind'&&sender.url===chrome.runtime.getURL('setup.html')){
    const {room,port,secret}=msg;
    if(!/^[1-9]\d{0,15}$/.test(room)||!/^\d{4,5}$/.test(port)||+port<1024||+port>65535||!/^[a-f0-9]{48}$/.test(secret)){
      reply({ok:false});return;
    }
    const active={tabId:sender.tab.id,room,port,secret,session:crypto.randomUUID()};
    chrome.storage.session.set({active,last:null}).then(()=>reply({ok:true}),()=>reply({ok:false}));
    return true;
  }
  if(msg.type==='attach'){
    const room=liveRoomId(sender.url);
    chrome.storage.session.get('active').then(({active})=>{
      const valid=active&&sender.tab.id===active.tabId&&room===active.room;
      reply(valid?{session:active.session}:null);
    },()=>reply(null));
    return true;
  }
});
