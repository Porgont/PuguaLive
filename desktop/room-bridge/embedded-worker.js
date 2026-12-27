// The desktop and external extensions use the same validation, batching,
// local HTTP receiver and retry behavior in worker.js.
importScripts('worker.js');
chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
  if(sender.id!==chrome.runtime.id||sender.frameId!==0||!sender.tab)return;
  if(msg.type==='bind'&&sender.url===chrome.runtime.getURL('setup.html')){
    const {room,port,secret,alias}=msg;
    if(alias&&!/^[1-9]\d{0,15}$/.test(alias)){reply({ok:false});return}
    if(!/^[1-9]\d{0,15}$/.test(room)||!/^\d{4,5}$/.test(port)||+port<1024||+port>65535||!/^[a-f0-9]{48}$/.test(secret)){
      reply({ok:false});return;
    }
    const active={tabId:sender.tab.id,room,alias,port,secret,session:crypto.randomUUID()};
    chrome.storage.session.set({active,last:null}).then(()=>reply({ok:true}),()=>reply({ok:false}));
    return true;
  }
  if(msg.type==='attach'){
    const room=liveRoomId(sender.url);
    chrome.storage.session.get('active').then(async ({active})=>{
      if(!active||!room||sender.tab.id!==active.tabId)return reply(null);
      // The server supplies the verified short ID for this specific room.
      if(room!==active.room){
        if(room!==active.alias)return reply(null);
        active.alias=active.room;active.room=room;
        await chrome.storage.session.set({active});
      }
      reply({session:active.session});
    }).catch(()=>reply(null));
    return true;
  }
});
