// Isolated world. No server key or host controls are exposed to the live page.
(()=>{
  const room=liveRoomId(location.href);
  if(!room||window.top!==window)return;
  const reader=createRoomReader(payload=>liveRoomId(location.href)===room
    ?chrome.runtime.sendMessage(payload):Promise.resolve({stop:true}));
  // Suppress off-screen gift effects without hiding chat nodes or pausing
  // the chat feed. The dedicated room regains its normal styling on focus.
  const quiet=document.createElement('style');
  quiet.textContent='*,*::before,*::after{animation-duration:.01ms!important;animation-iteration-count:1!important;transition-duration:.01ms!important;backdrop-filter:none!important}';
  function visibility(){quiet.media=document.hidden?'all':'not all'}
  visibility();document.head?.append(quiet);
  document.addEventListener('visibilitychange',visibility);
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
