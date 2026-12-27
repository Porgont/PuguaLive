// This extension-only page runs before any remote document is loaded.
// Neither the room nor the address bar receives a relay code.
const host=window.chrome.webview;
host.addEventListener('message',async ({data})=>{
  try {
    const [room,port,secret,alias]=data.split(':');
    const ready=await chrome.runtime.sendMessage({type:'bind',room,port,secret,alias});
    if(!ready?.ok)throw Error();
    host.postMessage('bound');
  } catch {host.postMessage('failed')}
},{once:true});
host.postMessage('ready');
