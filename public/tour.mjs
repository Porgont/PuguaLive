// Spotlight the live controls, including when they move between responsive panels.
// A modal in the top layer keeps keyboard focus out of the dimmed controls.
export function spotlight(steps, activate, restore) {
  const tour = document.createElement('dialog');
  tour.className = 'live-tour';
  tour.setAttribute('aria-labelledby','obTitle');
  tour.setAttribute('aria-describedby','obCopy');
  tour.innerHTML = '<div class="tour-ring" aria-hidden="true"></div>'+
    '<section class="tour-card"><header><span id="obCount"></span><div class="tour-track" aria-hidden="true"><i></i></div>'+
    '<button type="button" id="obSkip" class="btn linklike">跳过指引</button></header>'+
    '<div aria-live="polite" aria-atomic="true"><h3 id="obTitle"></h3><p id="obCopy"></p></div>'+
    '<footer><button type="button" class="btn" id="obPrev">上一步</button>'+
    '<button type="button" class="btn primary" id="obNext" autofocus></button></footer></section>';
  const get = sel => tour.querySelector(sel);
  const ring = get('.tour-ring'), card = get('.tour-card'), next = get('#obNext'), prev = get('#obPrev');
  let index = 0, frame = 0, observed = [], closed = false;
  const schedule = () => { if (!closed && !frame) frame=requestAnimationFrame(place); };
  const resize = new ResizeObserver(schedule);
  const clamp = (x,min,max) => Math.max(min,Math.min(max,x));
  const px = n => Math.round(n)+'px';
  const rect = node => node.getBoundingClientRect();
  const visible = node => node && rect(node).width && rect(node).height;

  function place() {
    frame=0;
    const w=tour.clientWidth, h=tour.clientHeight;
    if(!w || !h || closed)return;
    const step=steps[index];
    let nodes = step.targets().filter(visible);
    if(!nodes.length) nodes=[document.querySelector(step.fallback||'.mast')].filter(visible);
    if(!nodes.length){finish();return}
    if(nodes.length!==observed.length || nodes.some((node,i)=>observed[i]!==node)){
      for(const node of observed)resize.unobserve(node);
      observed=nodes;
      for(const node of nodes)resize.observe(node);
      // Center a distant target in both the inspector and the outer page.
      const r=rect(nodes[0]), bar=document.querySelector('.mast');
      const top=bar&&!bar.contains(nodes[0]) ? rect(bar).bottom : 0;
      const container=nodes[0].closest('#controls,#layersDock');
      const clip=container&&rect(container);
      if(r.top<top+3 || r.bottom>h-4 || (clip && (r.top<clip.top || r.bottom>clip.bottom)))
        nodes[0].scrollIntoView({block:'center',inline:'nearest',behavior:'instant'});
    }
    const rs=nodes.map(rect), pad=5, margin=10, gap=16;
    const l=clamp(Math.min(...rs.map(r=>r.left))-pad,2,w-4);
    const r=clamp(Math.max(...rs.map(r=>r.right))+pad,l+2,w-2);
    const t=clamp(Math.min(...rs.map(r=>r.top))-pad,2,h-4);
    const b=clamp(Math.max(...rs.map(r=>r.bottom))+pad,t+2,h-2);
    Object.assign(ring.style,{left:px(l),top:px(t),width:px(r-l),height:px(b-t)});
    const cw=card.offsetWidth, ch=card.scrollHeight+2;
    const cx=(l+r)/2, cy=(t+b)/2;
    // Prefer a full-size card beside the focus. On short screens constrain
    // the card itself rather than letting it cover the highlighted controls.
    const room={bottom:h-b-gap-margin,top:t-gap-margin,left:l-gap-margin,right:w-r-gap-margin};
    const side=room.bottom>=ch?'bottom':room.top>=ch?'top':room.left>=cw?'left':room.right>=cw?'right':
      room.top>room.bottom?'top':'bottom';
    const vertical=side==='top'||side==='bottom';
    card.style.maxHeight=px(Math.min(h-margin*2,vertical?Math.max(110,room[side]):h-margin*2));
    const height=card.offsetHeight;
    const x=clamp(vertical?cx-cw/2:side==='left'?l-gap-cw:r+gap,margin,w-cw-margin);
    const y=clamp(vertical?(side==='top'?t-gap-height:b+gap):cy-height/2,margin,h-height-margin);
    card.dataset.side=side;
    card.style.left=px(x);card.style.top=px(y);
    card.style.setProperty('--tip',px(clamp(vertical?cx-x:cy-y,20,(vertical?cw:height)-20)));
  }

  function show(i) {
    if(i>=steps.length){finish();return}
    if(i<0)return;
    index=i;
    const step=steps[index];
    activate(step);
    get('#obTitle').textContent=step.title;
    get('#obCopy').textContent=step.copy;
    get('#obCount').textContent=(index+1)+' / '+steps.length;
    get('.tour-track i').style.width=(100*(index+1)/steps.length)+'%';
    prev.disabled=!index;
    next.textContent=index===steps.length-1?'开始使用':'下一步';
    card.scrollTop=0;
    if(!tour.open)tour.showModal();
    if(!index||document.activeElement!==prev)next.focus({preventScroll:true});
    if(frame)cancelAnimationFrame(frame);
    place();
  }
  function keys(e) {
    if(closed)return;
    e.stopImmediatePropagation();
    if(!['Escape','ArrowLeft','ArrowRight'].includes(e.key))return;
    e.preventDefault();
    if(e.key==='Escape')finish();
    else show(index+(e.key==='ArrowLeft'?-1:1));
  }
  function finish() {
    if(closed)return;
    closed=true;
    cancelAnimationFrame(frame);resize.disconnect();
    window.removeEventListener('scroll',schedule,true);
    window.removeEventListener('keydown',keys,true);
    window.removeEventListener('resize',schedule);
    tour.close();tour.remove();
    restore();
  }

  document.body.append(tour);
  tour.addEventListener('cancel',e=>{e.preventDefault();finish()});
  tour.addEventListener('close',finish);
  get('#obSkip').onclick=finish;
  prev.onclick=()=>show(index-1);
  next.onclick=()=>show(index+1);
  window.addEventListener('keydown',keys,true);
  window.addEventListener('scroll',schedule,true);
  window.addEventListener('resize',schedule);
  resize.observe(card);
  show(0);
}
