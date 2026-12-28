// Only aggregates are kept in RAM. Do not persist raw chats, connection keys
// or viewer identifiers in scene backups or expose them to the OBS source.
const masked=/[*＊]{2,}|^(?:观众|匿名|匿名用户|匿名观众|神秘人|游客|神秘用户)$/;
const segmenter=typeof Intl.Segmenter==='function'?new Intl.Segmenter('zh',{granularity:'word'}):null;
export class SessionStats {
  constructor(){this.reset();this.started=0}
  reset(room='',now=Date.now()){
    this.room=room;this.started=now;this.ended=0;this.last=0;
    this.chat=0;this.gifts=0;this.guards=0;this.sc=0;this.amount=0;this.follows=0;
    this.people=new Set();this.words=new Map();this.bins=[];this.span=60000;
    this.seconds=Array.from({length:60},()=>({at:0,n:0}));
    this.retries=0;this.extra=0;this.merged=0;
  }
  update(info,now=Date.now()){
    if(info.mode==='idle'||info.mode==='public'&&info.state==='waiting'&&!info.canSupplement&&!info.source){
      if(this.started&&!this.ended)this.ended=now;
      return;
    }
    if((info.mode==='public'&&!info.canSupplement)||(info.mode==='open'&&!info.room))return;
    if(!this.started||this.ended)this.reset(info.room,now);
    if(info.room)this.room=info.room;
    this.retries=info.retries||0;this.extra=info.supplementCount||0;
  }
  // A late shared-ID correction can reveal a name. Never recount the event itself.
  revise(row){
    if(this.ended||row.history||row.type==='test'||row.type==='enter'||row.anonymous)return;
    if(row.user&&!masked.test(row.user)&&this.people.size<20000)this.people.add(row.user);
  }
  add(rows){
    for(const row of rows){
      if(row.history||row.type==='test')continue;
      const stamp=row.ts||Date.now();
      if(!this.started)this.reset('',stamp);
      this.last=Math.max(stamp,this.last);
      this.revise(row);
      if(row.type==='gift')this.gifts+=row.count||1;
      if(row.type==='guard')this.guards++;
      if(row.type==='follow')this.follows++;
      if(row.type==='sc'){this.sc++;this.amount+=row.price||0}
      if(row.type!=='chat')continue;
      this.chat++;
      const at=Math.floor(stamp/1000),bucket=this.seconds[at%60];
      if(bucket.at!==at){bucket.at=at;bucket.n=0}
      bucket.n++;
      // Limit both memory and the work required for a long session.
      let idx=Math.max(0,Math.floor((stamp-this.started)/this.span));
      while(idx>=1440){
        const merged=[];
        this.bins.forEach((v,i)=>{const k=i>>1;merged[k]=(merged[k]||0)+v});
        this.bins=merged;
        this.span*=2;idx=Math.floor(idx/2);
      }
      this.bins[idx]=(this.bins[idx]||0)+1;
      const text=row.text.toLowerCase().replace(/https?:\/\/\S+|\[[^\]]{0,40}\]/gu,' ');
      const count=word=>{
        if(word.length<2||word.length>16||/^\d+$/.test(word))return;
        const n=this.words.get(word)||0;
        if(n||this.words.size<4096)this.words.set(word,n+1);
      };
      if(segmenter){
        for(const part of segmenter.segment(text))if(part.isWordLike)count(part.segment);
      }else for(const word of text.match(/[\p{L}\p{N}]+/gu)||[])count(word);
    }
  }
  quality(now=Date.now()){
    const sec=Math.floor(now/1000);
    return {recent:this.seconds.reduce((sum,b)=>sum+(sec-b.at<60&&sec>=b.at?b.n:0),0),last:this.last,
      merged:this.merged,retries:this.retries,extra:this.extra};
  }
  summary(now=Date.now()){
    const elapsed=this.started?Math.max(0,(this.ended||now)-this.started):0;
    const words=[...this.words].sort((a,b)=>b[1]-a[1]).slice(0,10);
    // Downsample the chart to at most 60 points, keeping silent periods.
    const n=Math.max(this.bins.length,Math.floor(elapsed/this.span)+1);
    const step=Math.max(1,Math.ceil(n/60)),trend=Array(Math.ceil(n/step)).fill(0);
    this.bins.forEach((v,i)=>{trend[Math.floor(i/step)]+=v});
    return {...this.quality(now),room:this.room,started:this.started,ended:this.ended,elapsed,trend,period:step*this.span,
      chat:this.chat,people:this.people.size,gifts:this.gifts,guards:this.guards,sc:this.sc,amount:this.amount,follows:this.follows,words};
  }
}

// Evaluate fresh events at the service, once per session regardless of the
// number of open consoles. An action that changes the scene never recurses.
export class EventRules {
  constructor(){this.cooldowns=new Map()}
  actions(rules,rows,now=Date.now()){
    const actions=[],done=new Set();
    if(!rules?.length)return actions;
    for(const row of rows){
      if(row.history||row.type==='test')continue;
      let hay;
      for(const rule of rules){
        if(done.has(rule.id)||!rule.enabled||rule.trigger!==row.type)continue;
        if(rule.match){
          hay??=[row.text,row.user,row.gift,row.sceneId].filter(Boolean).join('\n').toLowerCase();
          if(!hay.includes(rule.match.trim().toLowerCase()))continue;
        }
        const last=this.cooldowns.get(rule.id);
        if(last!==undefined&&now-last<rule.cooldown*1000)continue;
        this.cooldowns.set(rule.id,now);
        if(this.cooldowns.size>1024)this.cooldowns.delete(this.cooldowns.keys().next().value);
        done.add(rule.id);actions.push(rule);
      }
    }
    return actions;
  }
}
