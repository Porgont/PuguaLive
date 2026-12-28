const percent=n=>Number.isFinite(n)?n.toFixed(1)+'%':'—';
const memory=n=>!Number.isFinite(n)?'—':n>=2**30?(n/2**30).toFixed(2)+' GiB':Math.round(n/2**20)+' MiB';

export function createResourceMeter(meter,hidden){
  const host=globalThis.chrome?.webview;
  const app=meter.querySelector('#appUsage');
  const put=(id,value)=>{
    const el=meter.querySelector('#'+id);
    if(el.textContent!==value)el.textContent=value;
  };
  let nativeAt=-Infinity,scheduled,request,fallback;
  function showApp(native,cpu,bytes){
    // Ordinary browsers cannot attribute their own tabs to the live tool.
    if(app.dataset.scope!==(native?'app':'service')){
      app.dataset.scope=native?'app':'service';
      put('appScope',native?'直播工具':'后台服务');
      app.title=native?'本地服务、托盘和独立窗口（含内置直播间）的 CPU 和私有提交内存，不含 OBS 或外部浏览器':
        '仅统计本地后台服务的 CPU 和常驻内存，不含控制台和 OBS';
    }
    put('appCpu',percent(cpu));put('appMemory',memory(bytes));
  }
  host?.addEventListener('message',({data})=>{
    if(hidden()||data?.kind!=='pugua.resources'||!Number.isFinite(data.bytes))return;
    clearTimeout(fallback);
    nativeAt=performance.now();
    showApp(true,data.cpu,data.bytes);
  });
  function serviceReading(cpu,bytes){
    if(!host)return showApp(false,cpu,bytes);
    // The local HTTP response can arrive before the native reply on restore.
    if(performance.now()-nativeAt>6500)fallback=setTimeout(()=>{
      if(!hidden())showApp(false,cpu,bytes);
    },800);
  }
  async function sample(){
    clearTimeout(scheduled);clearTimeout(fallback);
    request?.abort();
    if(hidden()||!meter.isConnected)return;
    const current=request=new AbortController();
    const timeout=setTimeout(()=>current.abort(),3500);
    try{
      try{host?.postMessage('pugua.resources')}catch{} // The browser fallback still works.
      const res=await fetch('./api/resources',{signal:current.signal,cache:'no-store'});
      if(!res.ok)throw Error();
      const data=await res.json();
      if(current!==request||hidden())return;
      serviceReading(data.serviceCpu,data.serviceBytes);
      put('systemCpu',percent(data.systemCpu));
      put('systemMemory',percent(100*(1-data.freeBytes/data.totalBytes)));
    }catch{
      if(current!==request||hidden())return;
      put('systemCpu','—');put('systemMemory','—');
      serviceReading(null,null);
    }finally{
      clearTimeout(timeout);
      if(current===request&&!hidden())scheduled=setTimeout(sample,3000);
    }
  }
  return sample;
}
