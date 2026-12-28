import {esc,fmt,geometry} from './core.mjs';
import {btn} from './controls.mjs';

const en=()=>document.documentElement.lang==='en';
const text=(zh,english)=>en()?english:zh;
const number=n=>Number(n||0).toLocaleString();
const time=stamp=>stamp?new Date(stamp).toLocaleTimeString([], {hour12:false}):'—';
const metric=([label,value])=>'<div><span>'+esc(label)+'</span><b>'+esc(String(value))+'</b></div>';
export const qualityPanel=()=>'<details class="source-options" id="qualityPanel"><summary>接收质量</summary><div class="live-metrics" id="qualityValues"></div><p class="note">仅统计本机收到的消息，补收先到也计入补收。排队数取最近一次上报，等待时间取最近一批中等待最久的消息。跳过数只统计本机转发队列，无法推算平台漏收率。</p></details>';
export function qualityValues(s,b){
  const socket=(b.mode==='open'||b.source==='socket')&&['waiting','online'].includes(b.state);
  const state=socket?text('已连接','Connected'):b.retryAt?text('等待重连','Reconnecting'):b.state==='pending'?text('连接中','Connecting'):text('未连接','Disconnected');
  const sup={online:['补收中','Online'],paused:['已暂停','Paused'],pending:['连接中','Connecting'],missing:['未找到聊天区','No chat list']};
  return [
    [text('实时连接','Real-time feed'),state],
    [b.autoSupplement?text('内置直播间','Built-in room'):text('网页补收','Browser supplement'),text(...(sup[b.supplement]||['未开启','Off']))],
    [text('近一分钟弹幕','Chat · last minute'),number(s.recent)],
    [text('额外补收','Added by supplement'),number(s.extra)],
    [text('合并重复消息','Cross-source merges'),number(s.merged)],
    [text('重连尝试','Retry attempts'),number(s.retries)],
    [text('最后一条消息','Last message'),time(s.last)],
    ...(s.queues||[]).flatMap(q=>{
      const label=q.source==='page'?text('独立页','Guest'):text('补收','Relay');
      return [
        [label+text('排队',' queue'),q.pending===null?'—':number(q.pending)],
        [label+text('等待时间',' wait'),q.pending===null||q.delay==null?'—':number(q.delay)+' ms'],
        [label+text('队列跳过',' skipped'),number(q.skipped)]
      ];
    })
  ].map(metric).join('');
}
export function outputSummary(report){
  const active=report.rows.filter(r=>!r.closed),confirmed=active.filter(r=>r.synced&&report.now-r.synced<36000&&r.version===report.version);
  const split=confirmed.filter(r=>r.parts);
  return {active,confirmed,split};
}
export function monitorMarkup(report,c,name){
  const {active,confirmed,split}=outputSummary(report),g=geometry(c);
  const rows=report.rows.map(r=>{
    const offline=!!r.closed,late=!offline&&(!r.synced||report.now-r.synced>=36000),current=r.version===report.version;
    const label=offline?text('已离线','Offline'):late?text('等待回执','Waiting'):!current?text('同步中','Syncing'):text('接收中','Receiving');
    const selection=r.parts?.map(id=>id==='foreground'?text('全部前景','Foreground'):name(id)||id).join(' · ')||text('完整画面','Full output');
    const client=r.kind==='obs'?'OBS':r.kind==='bili'?text('直播姬','Bilibili Live'):text('浏览器源','Browser source');
    const size=r.w?r.w+' × '+r.h:'—',mismatch=r.w&&(r.w!==g.w||r.h!==g.h);
    return '<section class="source-reading"><div><b>'+esc(selection)+'</b><span class="'+(offline?'dim':late||!current?'caution':'good')+'">'+label+'</span></div>'+
      '<p>'+client+' · '+size+(mismatch?' · '+text('与场景尺寸不同','Size differs from scene'):'')+'</p>'+
      '<small>'+text('上次确认 ','Last confirmation ')+time(r.synced)+' · '+text('收到 ','Received ')+number(r.seen)+text(' 次更新',' updates')+'</small>'+
      (r.parts&&!offline?'<p>'+esc(r.active.map(name).join('、')||text('当前场景中无可见组件','No visible layers in this scene'))+'</p>':'')+'</section>';
  }).join('');
  return '<div class="live-metrics summary-grid">'+[[text('已连接','Connected'),active.length],[text('同步正常','Synced'),confirmed.length],[text('分离输出','Split outputs'),split.length]].map(metric).join('')+'</div>'+
    '<p class="note">'+text('当前场景','Scene')+' '+g.w+' × '+g.h+' · '+text('每 15 秒确认一次，含浏览器预览。仅能确认页面收到更新，无法判断是否正在推流。','Acknowledged every 15 seconds, including previews. This cannot confirm a live broadcast.')+'</p>'+
    (rows||'<p class="live-empty">'+text('还没有输出页连接。请把输出链接添加为浏览器源。','No connected pages yet. Add an output URL as a browser source.')+'</p>');
}
function totals(s){
  return [[text('接收时长','Duration'),fmt(Math.floor(s.elapsed/1000))],[text('弹幕','Chat'),number(s.chat)],
    [text('互动昵称','Unique names'),number(s.people)+(s.people>=20000?'+':'')],[text('礼物件数','Gifts'),number(s.gifts)],
    [text('醒目留言','Super Chats'),number(s.sc)],[text('上舰','Memberships'),number(s.guards)],
    [text('新增关注','Follows'),number(s.follows)],[text('补收弹幕','Added by supplement'),number(s.extra)]];
}
function trendTitle(s){
  return text('弹幕走势 · 每 ','Chat · ')+Math.round(s.period/60000)+text(' 分钟',' min intervals');
}
function meta(s){
  return text('房间 ','Room ')+(s.room||'—')+'  ·  '+new Date(s.started).toLocaleString()+' – '+(s.ended?time(s.ended):text('现在','now'));
}
function note(){
  return text('统计本机本次连接期间收到的消息，不含历史和测试消息。人数按可识别昵称估算，匿名用户不计。','Local session only, excluding history and tests. People are estimated by visible nicknames, excluding anonymous users.');
}
export function summaryMarkup(s){
  if(!s.started)return '<p class="live-empty">连接直播间后，这里会显示本场数据和弹幕走势。</p>';
  const max=Math.max(1,...s.trend);
  const bars=s.trend.map(n=>'<i title="'+n+'" style="height:'+Math.max(2,n*100/max)+'%"></i>').join('');
  const words=s.words.map(([w,n])=>'<span>'+esc(w)+' <b>× '+n+'</b></span>').join('');
  return '<p class="note">'+esc(meta(s))+'</p><div class="live-metrics summary-grid">'+totals(s).map(metric).join('')+'</div>'+
    '<div class="part-header"><b>'+trendTitle(s)+'</b><small>'+text('峰值 ','Peak ')+Math.max(...s.trend)+'</small></div><div class="summary-chart">'+bars+'</div>'+
    '<b>'+text('高频词','Top words')+'</b><div class="summary-words">'+(words||'—')+'</div><p class="note">'+note()+'</p>'+
    '<div class="dialog-actions end">'+btn('sessionSummary','undo','刷新','secondary')+btn('saveSummary','download','导出总结长图','primary')+'</div>';
}
export async function downloadSummary(s){
  if(!s?.started)return;
  const el=document.createElement('canvas');el.width=1080;el.height=1640;
  const ctx=el.getContext('2d'),ink='#132c50',muted='#526d92',blue='#225fdd';
  const rect=(x,y,w,h,r,color)=>{ctx.fillStyle=color;ctx.beginPath();ctx.roundRect(x,y,w,h,r);ctx.fill()};
  const print=(v,x,y,size,color=ink,max=940,weight=600)=>{
    ctx.font=weight+' '+size+'px "Segoe UI", "Microsoft YaHei", sans-serif';ctx.fillStyle=color;ctx.fillText(String(v),x,y,max);
  };
  rect(0,0,1080,1640,0,'#edf5ff');rect(0,0,1080,246,0,'#113b89');
  print(text('蒲瓜牌直播工具','Pugua Live'),64,66,26,'#c3dbff');
  print(text('本场直播总结','Session summary'),64,146,62,'white');
  print(meta(s),64,204,27,'#e2f0ff');
  totals(s).forEach(([k,v],i)=>{
    const x=60+i%2*490,y=288+Math.floor(i/2)*143;
    rect(x,y,468,124,20,'#ffffff');print(k,x+28,y+42,26,muted);print(v,x+28,y+95,44,ink,400);
  });
  print(trendTitle(s),62,920,34);
  const peak=Math.max(...s.trend),dx=920/s.trend.length;
  print(text('峰值 ','Peak ')+peak,802,920,26,blue,214);
  rect(60,954,958,230,20,'white');
  s.trend.forEach((n,i)=>{
    const h=Math.max(4,170*n/Math.max(1,peak));
    rect(80+i*dx,1156-h,Math.min(dx*.8,75),h,3,blue);
  });
  print(text('高频词','Top words'),62,1256,34);
  if(!s.words.length)print('—',64,1320,28,muted);
  s.words.forEach(([w,n],i)=>{
    const x=64+i%2*484,y=1318+Math.floor(i/2)*48;
    print(w,x,y,28,ink,308);print('× '+number(n),x+332,y,26,blue,120);
  });
  const msg=note();
  print(msg.slice(0,Math.ceil(msg.length/2)),62,1570,23,muted,950,400);
  print(msg.slice(Math.ceil(msg.length/2)),62,1603,23,muted,950,400);
  const blob=await new Promise(resolve=>el.toBlob(resolve,'image/png'));
  if(!blob)throw Error('长图生成失败，请重试。');
  const link=document.createElement('a');link.download='PuguaLive-'+s.started+'.png';
  link.href=URL.createObjectURL(blob);link.click();setTimeout(()=>URL.revokeObjectURL(link.href),30000);
}
