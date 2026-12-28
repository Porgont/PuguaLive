import test from 'node:test';
import assert from 'node:assert/strict';
import {cpuDelta,resourceUsage} from '../lib/resource-usage.mjs';
import {shell,designPane} from '../public/ui.mjs';
import {normalize} from '../public/core.mjs';

test('CPU is a share of all processors and starts a new interval after sleep',()=>{
  const first={at:1000,cores:4,total:8000,idle:6000,used:120000};
  const next={at:3000,cores:4,total:16000,idle:10000,used:2120000};
  assert.deepEqual(cpuDelta(first,next),{serviceCpu:25,systemCpu:50});
  for(const prev of [null,next,{...first,at:-12000},{...first,cores:8}]){
    assert.deepEqual(cpuDelta(prev,next),{serviceCpu:null,systemCpu:null});
  }
  const data=resourceUsage();
  assert.ok(data.serviceBytes>0&&data.totalBytes>=data.freeBytes&&data.freeBytes>=0);
});

test('the header and layout picker share all modes, and only the local editor has a resource meter',()=>{
  const local=shell({local:true});
  const modes=markup=>[...markup.matchAll(/data-key="performanceMode" data-val="([^"]+)"/g)].map(m=>m[1]);
  assert.deepEqual(modes(local),['quality','balanced','low']);
  assert.deepEqual(modes(local),modes(designPane(normalize({}),'layout')));
  assert.match(local,/id="resourceMeter"/);
  for(const other of [{local:false},{local:true,publicMode:true},{draft:true}]){
    assert.doesNotMatch(shell(other),/id="resourceMeter"/);
  }
  assert.doesNotMatch(shell({draft:true}),/class="performance-picker"/);
});
