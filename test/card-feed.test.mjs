import test from 'node:test';
import assert from 'node:assert/strict';
import {normalize} from '../public/core.mjs';
import {CardFeed} from '../public/stream.mjs';

function fixture(options,settings={}){
  const feed=new CardFeed(false,()=>10000),frames=[];
  feed.node={clientHeight:100};
  feed.c={...normalize({cardOptions:options,...settings}),cardUnit:1};
  feed.limit=feed.c.cardLimit;
  feed.render=items=>frames.push(items);
  return {feed,frames};
}

test('idle ticks skip rebuilding cards, including permanent and disabled messages',()=>{
  const {feed,frames}=fixture({gift:{on:false,seconds:1},sc:{seconds:3}},{cardMinPrice:10});
  feed.draw([{id:'m',type:'message',ts:10000},{id:'g',type:'gift',ts:10000},
    {id:'s',type:'sc',price:5,ts:10000}],10000,false,[]);
  for(let t=11000;t<71000;t+=1000)feed.tick(t);
  assert.equal(frames.length,1);
  assert.deepEqual(frames[0].map(r=>r.id),['m']);
  assert.equal(feed.nextDraw,Infinity);
});

test('each gift expires separately before the combo threshold and SC pin are applied',()=>{
  const {feed,frames}=fixture({gift:{seconds:4},sc:{seconds:6}},{cardMinGift:2});
  const gift={type:'gift',user:'A',gift:'Flower',count:1};
  feed.draw([{id:'a',ts:8000,...gift},{id:'b',ts:9000,...gift},
    {id:'m',type:'message',ts:9500},{id:'s',type:'sc',ts:10000}],10000,false,[]);
  assert.deepEqual(frames[0].map(r=>r.id),['s','a','m']);
  assert.equal(frames[0][1].count,2);
  feed.tick(11999);
  assert.equal(frames.length,1);
  feed.tick(12000);
  assert.deepEqual(frames.at(-1).map(r=>r.id),['s','m']);
  feed.tick(16000);
  assert.deepEqual(frames.at(-1).map(r=>r.id),['m']);
  assert.equal(feed.nextDraw,Infinity);
});

test('manual previews interrupt and then resume the rotating samples at their current slot',()=>{
  const {feed,frames}=fixture({gift:{seconds:2}});
  feed.draw([],8400,true,[['Viewer','Hello']]);
  feed.tick(9999);
  assert.equal(frames.length,1);
  feed.preview('gift');feed.preview('gift');
  assert.equal(frames.at(-1)[0].count,6);
  assert.equal(feed.nextDraw,12000);
  feed.tick(12000);
  assert.equal(frames.at(-1)[0].id,'sample-2');
  feed.tick(12600);
  assert.equal(frames.at(-1)[0].id,'sample-3');
  feed.draw([],13000,false,[]);
  assert.deepEqual(frames.at(-1),[]);
  assert.equal(feed.nextDraw,Infinity);
});
