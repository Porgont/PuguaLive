import test from 'node:test';
import assert from 'node:assert/strict';
import {mergeChatWindow} from '../public/stage.mjs';
import {chatBatch} from '../lib/device.mjs';

test('message deltas evict old rows, correct by ID and recover on a new full window',()=>{
  const rows=Array.from({length:32},(_,id)=>({id}));
  const next=mergeChatWindow(rows,7,{seq:8,append:[{id:32},{id:33}],count:32});
  assert.deepEqual(next,[...rows.slice(2),{id:32},{id:33}]);
  const changes=[{id:31,user:'name'},{id:32,user:'other'}];
  const packet={seq:9,changes,removed:[4],count:31};
  const revised=mergeChatWindow(next,8,packet);
  assert.equal(revised.some(m=>m.id===4),false);
  assert.deepEqual(revised.slice(-3),[...changes,{id:33}]);
  assert.equal(mergeChatWindow(next,7,packet),null);
  assert.equal(mergeChatWindow(next,8,{...packet,count:32}),null);
  assert.equal(mergeChatWindow(next,8,{...packet,changes:[{id:102}]}),null);
  assert.deepEqual(mergeChatWindow(next,8,{seq:19,rows:[]}),[]);
  assert.equal(mergeChatWindow(next,8,rows),rows);
});

test('large batches require negotiated local support, not a client flag alone',()=>{
  const messages=Array.from({length:96},(_,i)=>({user:'user',text:'test',key:'dm:'+(i+1)}));
  const packet={room:'123',messages,bridgeVersion:2};
  assert.throws(()=>chatBatch(packet));
  assert.equal(chatBatch(packet,96).messages.length,96);
  assert.throws(()=>chatBatch({...packet,messages:[...messages,messages[0]]},96));
});
