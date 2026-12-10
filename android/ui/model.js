import {pipeline,env} from './transformers.min.js';
env.allowRemoteModels=false;
env.localModelPath=new URL('./models/',import.meta.url).href;
env.useBrowserCache=false;
env.backends.onnx.wasm.numThreads=1;
env.backends.onnx.wasm.wasmPaths=new URL('./',import.meta.url).href;
let model;
const cache=new Map();
async function vector(s){
  if(cache.has(s)) return cache.get(s);
  model ||= await pipeline('feature-extraction','e5',{quantized:true});
  const result=await model('query: '+s,{pooling:'mean',normalize:true});
  if(cache.size>=2000)cache.clear();
  cache.set(s,result.data); return result.data;
}
export async function match(parts,topics,threshold){
 const vectors=[];for(const s of parts)vectors.push(await vector(s));
 const hits=[];
 for(const t of topics){
  let score=-1,evidence='';
  for(const s of [t.name,...t.examples]){
   const v=await vector(s);
   vectors.forEach((q,i)=>{const dot=q.reduce((n,x,k)=>n+x*v[k],0);if(dot>score){score=dot;evidence=parts[i]}});
  }
  if(score>=threshold)hits.push([t.id,'شباهت مفهومی · '+evidence]);
 }
 return hits;
}
