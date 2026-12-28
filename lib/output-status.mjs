import {randomUUID} from 'node:crypto';
import {outputParts,layerKind,includesOutput,layerStack,isHidden} from '../public/core.mjs';

// Only split sources opt into selective event delivery. A previously exported
// browser source without this handshake keeps receiving the full feed.
export class Outputs {
  constructor(){this.live=new Map();this.closed=[]}
  start(raw,agent){
    const token=randomUUID(),parts=outputParts(raw);
    const kind=/obs(-browser|studio)|\bOBS\//i.test(agent)?'obs':/bilibili.*live|blive/i.test(agent)?'bili':'browser';
    this.live.set(token,{kind,parts,opened:Date.now(),synced:0,version:-1,w:0,h:0,seen:0});
    return token;
  }
  ack({token,w,h,version,seen},latest){
    const row=this.live.get(token);
    if(!row||![w,h,version,seen].every(Number.isSafeInteger)||w<1||h<1||w>32768||h>32768||
       version<row.version||version>latest||seen<row.seen)return false;
    Object.assign(row,{w,h,version,seen,synced:Date.now()});return true;
  }
  close(token){
    const row=this.live.get(token);
    if(!row)return;
    this.live.delete(token);
    this.closed.unshift({...row,closed:Date.now()});
    this.closed.length=Math.min(this.closed.length,24);
  }
  subscriptions(token,config){
    const parts=this.live.get(token)?.parts;
    if(!parts||parts.includes('foreground'))return null;
    const kinds=new Set(parts.map(id=>layerKind(config,id)));
    for(const id of layerStack(config))if(includesOutput(config,parts,id))kinds.add(layerKind(config,id));
    const types=new Set();
    if(kinds.has('chat')||kinds.has('cards')||kinds.has('rolling'))types.add('messages');
    if(kinds.has('ranking'))types.add('ranking');
    if(kinds.has('spectrum'))types.add('spectrum');
    if(['music','lyrics','songtitle','vinyl'].some(k=>kinds.has(k)))types.add('music');
    return types;
  }
  report(config,version){
    const now=Date.now(),visible=layerStack(config).filter(id=>!isHidden(config,id));
    return {now,version,rows:[...this.live.values(),...this.closed.filter(x=>now-x.closed<3600000)].map(row=>({
      ...row,active:row.closed?[]:visible.filter(id=>includesOutput(config,row.parts,id))
    }))};
  }
}
