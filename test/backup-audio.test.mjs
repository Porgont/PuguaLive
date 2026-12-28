import test from 'node:test';
import assert from 'node:assert/strict';
import {audioRefs,importScene,restore} from '../public/files.mjs';

const id='a'.repeat(32)+'.wav',encoded='data:audio/wav;base64,UklGRgAAAABXQVZF';
const config={scene:'game',canvas:'16:9',cardOptions:{gift:{sound:'custom',chimeFile:id}}};
const file=(fields={})=>new File([JSON.stringify({app:'HoshiLive',version:1,config,media:{},...fields})],'backup.json');
const confirm=(_title,_message,_label,install)=>install();

test('incomplete audio manifests stop project and scene imports before uploading or switching',async()=>{
  for(const audio of [[id],[],null,[id,'b'.repeat(32)+'.mp3']]){
    const fields={audio,media:audio?.length===1?{}:{[id]:encoded}};
    await assert.rejects(restore(file(fields),assert.fail,confirm,assert.fail),/音频/);
    const scene=await importScene(file({...fields,app:'PuguaScene'}));
    await assert.rejects(scene.install(assert.fail),/音频/);
  }
});

test('legacy backups without an audio manifest keep existing local references',async()=>{
  let restored;
  await restore(file(),assert.fail,confirm,c=>restored=c);
  assert.deepEqual(audioRefs(restored),[id]);
  const scene=await importScene(file({app:'PuguaScene'}));
  await scene.install(assert.fail);
  assert.deepEqual(audioRefs(scene.config),[id]);
});

test('embedded chimes use the audio endpoint and a mismatched upload never replaces the project',async()=>{
  const complete=file({audio:[id],media:{[id]:encoded}});
  let calls=0,restored;
  const api=async(path,body,raw)=>{
    calls++;assert.equal(path,'upload-audio');assert.equal(raw,true);
    assert.equal(body.type,'audio/wav');assert.equal(body.size,12);
    return {id};
  };
  await restore(complete,api,confirm,c=>restored=c);
  await (await importScene(complete)).install(api);
  assert.equal(calls,2);assert.deepEqual(audioRefs(restored),[id]);
  await assert.rejects(restore(complete,async()=>({id:'bad'}),confirm,assert.fail),/音频校验/);
});
