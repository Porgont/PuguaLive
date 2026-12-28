// Offline browser check. Set PLAYWRIGHT_MODULE to Playwright's index.mjs for
// a non-local installation. Set READER_BASE to compare a previous reader.js.
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {pathToFileURL} from 'node:url';
const {chromium}=await import(process.env.PLAYWRIGHT_MODULE?pathToFileURL(process.env.PLAYWRIGHT_MODULE):'playwright');
const browser=await chromium.launch({headless:true,...(process.platform==='win32'?{channel:'msedge'}:{})});
try{
  const page=await browser.newPage();
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  await page.route('**/*',route=>route.fulfill({contentType:'text/html',
    body:'<div id="player"></div><section><div class="chat-items"></div></section>'}));
  async function run(code,n,reduce=false){
    await page.goto('https://example.test/123');
    await page.addScriptTag({content:code});
    await page.evaluate(async ({n,reduce})=>{
      const rows=window.rows=[],batches=window.batches=[];
      window.reader=createRoomReader(({rows:items,skipped,pending,delay})=>{
        if(items.length){
          batches.push({size:items.length,pending,skipped,delay,first:items[0].key});
          if(reduce&&batches.length===1)return {retry:true,reduce:true};
          rows.push(...items.map(i=>i.key));
          window.elapsed=performance.now()-start;
        }
        return {ok:true,maxBatch:96};
      });
      window.addRows=(dest,start,n)=>{
        const block=document.createDocumentFragment();
        for(let i=start;i<start+n;i++){
          const row=document.createElement('div');
          row.className='chat-item';
          Object.assign(row.dataset,{msgId:String(i),danmaku:'测试'+i,uname:'主播'});
          block.append(row);
        }
        dest.append(block);
      };
      const list=document.querySelector('.chat-items');
      addRows(list,8888,1);
      await reader.start({history:false});
      const start=performance.now();
      addRows(list,1,n);
    },{n,reduce});
    await page.waitForFunction(n=>rows.length>=n,Math.min(n,1024),{timeout:15000});
    const out=await page.evaluate(()=>({rows,batches,elapsed:Math.round(elapsed)}));
    const total=Math.min(n,1024);
    assert.deepEqual(out.rows,Array.from({length:total},(_,i)=>'dm:'+(i+1+n-total)));
    const last=out.batches.at(-1);
    console.log({count:out.rows.length,batches:out.batches.length,ms:out.elapsed,skipped:last.skipped,pending:last.pending});
    if(reduce)assert.equal(out.batches[0].first,out.batches[1].first);
    return out;
  }
  const src=readFileSync(new URL('../../browser-bridge/reader.js',import.meta.url),'utf8');
  if(process.env.READER_BASE)await run(readFileSync(process.env.READER_BASE,'utf8'),512);
  const {batches}=await run(src,512);
  assert.ok(batches.every(b=>b.size<=96&&b.skipped===0&&b.delay>=0));
  assert.equal(batches[0].size,96);
  assert.equal(batches.at(-1).pending,0);
  await page.evaluate(async ()=>{
    const block=document.createElement('div');
    block.className='chat-list';
    addRows(block,513,1);
    document.querySelector('.chat-items').replaceWith(block);
    await Promise.resolve();
    const item=block.firstChild;
    for(let i=514;i<=520;i++){
      Object.assign(item.dataset,{msgId:String(i),danmaku:'回收复用'+i});
      await Promise.resolve();
    }
    const iframe=document.createElement('iframe');
    iframe.src='/blanc/123';
    const load=new Promise(resolve=>iframe.onload=()=>resolve());
    document.body.append(iframe);await load;
    addRows(iframe.contentDocument.querySelector('.chat-items'),521,1);
  });
  await page.waitForFunction(()=>rows.length>=521,undefined,{timeout:2000});
  assert.deepEqual(await page.evaluate(()=>rows.slice(512)),Array.from({length:9},(_,i)=>'dm:'+(i+513)));
  await page.evaluate(()=>reader.stop());
  const overflow=await run(src,1300,true);
  assert.equal(overflow.batches.at(-1).skipped,276);
  assert.equal(overflow.batches.at(-1).pending,0);
  assert.equal(overflow.batches[1].size,48);
  assert.deepEqual(errors,[]);
  console.log('PASS burst, history, remount, virtual list, iframe, bounded queue, retry');
}finally{await browser.close()}
