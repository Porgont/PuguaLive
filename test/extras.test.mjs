import test from 'node:test';import assert from 'node:assert/strict';
import {normalize,defaults} from '../public/core.mjs';
test('scene transition defaults and choices normalize',()=>{
  assert.equal(defaults.sceneTransition,'fade');
  const a=normalize({sceneTransition:'zoom',sceneTransitionMs:900});assert.equal(a.sceneTransition,'zoom');assert.equal(a.sceneTransitionMs,900);
  assert.equal(normalize({sceneTransition:'bad'}).sceneTransition,'fade');
  assert.equal(normalize({sceneTransitionMs:99999}).sceneTransitionMs,2000);
});
test('event rules are normalized, capped and keep cooldown',()=>{
  const c=normalize({eventRules:[{id:'r1',name:'晚安下播',trigger:'chat',match:'晚安',action:'scene',value:'scene-1',cooldown:15},{trigger:'hack',action:'nope'}]});
  assert.equal(c.eventRules.length,2);assert.equal(c.eventRules[0].id,'r1');assert.equal(c.eventRules[0].cooldown,15);
  assert.equal(c.eventRules[1].trigger,'chat');assert.equal(c.eventRules[1].action,'scene');
  const many=normalize({eventRules:Array.from({length:40},(_,i)=>({name:'r'+i,trigger:'gift',action:'toast'}))});
  assert.equal(many.eventRules.length,24);
});
