import os from 'node:os';

// Only the visible local editor requests samples. No polling or broadcast on
// the service, and multiple open editors share the same one-second sample.
let previous,latest;
export function resourceUsage(){
  const at=performance.now();
  if(previous&&at-previous.at<1000)return latest;
  const cores=os.cpus();
  let total=0,idle=0;
  for(const {times:t} of cores){
    idle+=t.idle;
    // Windows includes interrupt time in the kernel time reported as sys.
    total+=t.user+t.nice+t.sys+t.idle+(process.platform==='win32'?0:t.irq);
  }
  const {user,system}=process.cpuUsage();
  const next={at,total,idle,used:user+system,cores:cores.length};
  const cpu=cpuDelta(previous,next);
  previous=next;
  latest={...cpu,serviceBytes:process.memoryUsage.rss(),totalBytes:os.totalmem(),freeBytes:os.freemem()};
  return latest;
}

export function cpuDelta(prev,next){
  // A long gap usually means the window was minimized. Warm up a new
  // interval instead of reporting an average from the previous session.
  const elapsed=next.at-prev?.at;
  if(!prev||!next.cores||prev.cores!==next.cores||elapsed<=0||elapsed>10000||next.total<=prev.total)
    return {systemCpu:null,serviceCpu:null};
  const percent=n=>Math.max(0,Math.min(100,100*n));
  return {
    systemCpu:percent(1-(next.idle-prev.idle)/(next.total-prev.total)),
    serviceCpu:percent((next.used-prev.used)/(elapsed*1000*next.cores))
  };
}
