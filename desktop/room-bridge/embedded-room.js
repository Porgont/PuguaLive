// Isolated world. No server key or host controls are exposed to the live page.
(()=>{
  const room=liveRoomId(location.href);
  if(!room||window.top!==window)return;
  const reader=createRoomReader(payload=>liveRoomId(location.href)===room
    ?chrome.runtime.sendMessage(payload):Promise.resolve({stop:true}));
  let epoch=0;
  function stop(){epoch++;reader.stop()}
  async function attach(){
    const id=++epoch;
    try {
      const data=await chrome.runtime.sendMessage({type:'attach'});
      if(id===epoch&&data?.session&&liveRoomId(location.href)===room)
        await reader.start({session:data.session,history:false});
    } catch {if(id===epoch)stop()}
  }
  addEventListener('pagehide',stop);
  addEventListener('pageshow',event=>{if(event.persisted)attach()});
  attach();
})();
