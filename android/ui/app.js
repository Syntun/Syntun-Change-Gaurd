const $=id=>document.getElementById(id);
const element=(tag,text='')=>{const e=document.createElement(tag);e.textContent=text;return e};
const copy=o=>JSON.parse(JSON.stringify(o));
const lines=s=>s.split('\n').map(x=>x.trim()).filter(Boolean);
const norm=s=>s.normalize('NFKC').toLowerCase().replace(/[يى]/g,'ی').replace(/ك/g,'ک').replace(/[ـ\u064b-\u065f]/g,'').replace(/\u200c/g,' ').replace(/\s+/g,' ').trim();
const seed=await(await fetch('./seed_topics.json')).json();
const local=()=>JSON.parse(localStorage.getItem('catalog')||'null')||copy(seed);
let catalog=local(),network=null,stamp=null,editing=null,epoch=0,busy=false;
function message(s=''){$('msg').textContent=s}
function action(id,fn){$(id).onclick=async()=>{if(busy)return;busy=true;try{message();await fn()}catch(e){message(e.message)}finally{busy=false}}}
function tab(id){for(const p of document.querySelectorAll('section'))p.hidden=p.id!==id;for(const b of document.querySelectorAll('nav button'))b.setAttribute('aria-current',String(b.dataset.tab===id));message()}
for(const b of document.querySelectorAll('nav button'))b.onclick=()=>tab(b.dataset.tab);
function refresh(){
 epoch++;$('mode').textContent=network?'شبکهٔ مشترک':'روی گوشی';$('threshold').value=catalog.threshold;
 $('list').replaceChildren();$('editor').hidden=true;$('results').replaceChildren();$('share').hidden=true;$('status').textContent='';
 for(const t of catalog.topics){const b=element('button',t.name+(t.enabled?'':' (غیرفعال)'));b.onclick=()=>edit(t);$('list').append(b)}
}
async function request(n,method,data){
 const r=await fetch(n.url+'/catalog',{method,redirect:'error',cache:'no-store',headers:{Authorization:'Bearer '+n.token,...(data?{'Content-Type':'application/json'}:{})},body:data?JSON.stringify(data):undefined});
 if(!r.ok)throw Error(r.status===409?'همکارتان فهرست را تغییر داده است. دوباره دریافت کنید.':'اتصال ناموفق؛ نشانی، کلید و گواهی درگاه را بررسی کنید.');return r.json()
}
async function save(next){
 if(network)stamp=(await request(network,'PUT',{stamp,catalog:next})).stamp;
 else localStorage.setItem('catalog',JSON.stringify(next));catalog=next;refresh();message('ذخیره شد.')
}
function rule(w={}){
 const row=element('fieldset');row.dataset.id=w.id||crypto.randomUUID();
 for(const [key,text,max] of [['area','بخش',200],['text','متن هشدار',2000]]){const l=element('label',text),i=element('input');i.className=key;i.maxLength=max;i.required=key==='text';i.value=w[key]||'';l.append(i);row.append(l)}
 const s=element('select');s.setAttribute('aria-label','اهمیت');for(const v of ['کم','متوسط','زیاد'])s.add(new Option(v,v));s.value=w.severity||'متوسط';row.append(s);
 const b=element('button','حذف هشدار');b.type='button';b.onclick=()=>row.remove();row.append(b);$('rules').append(row)
}
function edit(t){editing=t?.id||null;$('editor').hidden=false;$('name').value=t?.name||'';$('enabled').checked=t?.enabled??true;
 for(const k of ['aliases','examples'])$(k).value=(t?.[k]||[]).join('\n');$('rules').replaceChildren();(t?.warnings||[]).forEach(rule);$('remove').hidden=!editing;$('name').focus()}
action('add',()=>edit());action('addRule',()=>rule());
action('remove',async()=>{if(editing&&confirm('این موضوع و هشدارهایش حذف شوند؟'))await save({...catalog,topics:catalog.topics.filter(t=>t.id!==editing)})});
$('editor').onsubmit=async e=>{e.preventDefault();if(busy)return;busy=true;try{
 const t={id:editing||crypto.randomUUID(),name:$('name').value.trim(),enabled:$('enabled').checked,aliases:lines($('aliases').value),examples:lines($('examples').value),warnings:[...$('rules').children].map(r=>({id:r.dataset.id,area:r.querySelector('.area').value.trim(),text:r.querySelector('.text').value.trim(),severity:r.querySelector('select').value}))};
 if(!t.name||t.warnings.some(w=>!w.text)||t.aliases.length>100||t.examples.length>100||t.warnings.length>200||t.aliases.some(s=>s.length>200)||t.examples.some(s=>s.length>1000))throw Error('نام، تعداد موارد یا طول متن را بررسی کنید.');
 const next=copy(catalog),i=next.topics.findIndex(x=>x.id===t.id);if(i<0)next.topics.push(t);else next.topics[i]=t;if(next.topics.length>500)throw Error('حداکثر ۵۰۰ موضوع');await save(next)
 }catch(e){message(e.message)}finally{busy=false}};
action('apply',async()=>{const v=Number($('threshold').value);if(!(v>=.5&&v<=.99))throw Error('آستانه بین ۰٫۵۰ و ۰٫۹۹ است.');await save({...catalog,threshold:v});localStorage.setItem('semantic',String($('semantic').checked))});
action('local',()=>{catalog=local();network=null;stamp=null;localStorage.removeItem('server');refresh()});
action('connect',async()=>{const u=new URL($('url').value);if(u.protocol!=='https:'||u.username||u.password)throw Error('نشانی HTTPS وارد کنید.');const n={url:u.origin,token:$('key').value};const r=await request(n,'GET');if(!r.catalog?.topics)throw Error('ابتدا بانک را از ویندوز راه‌اندازی کنید.');network=n;catalog=r.catalog;stamp=r.stamp;localStorage.setItem('server',u.origin);refresh();message('فهرست مشترک دریافت شد.')});
const words=s=>norm(s).match(/[\p{L}\p{M}\p{N}_]+/gu)||[];
function phrase(text,p){const a=words(p);return a.length>0&&(' '+words(text).join(' ')+' ').includes(' '+a.join(' ')+' ')}
action('run',async()=>{
 const input=$('input').value.trim();if(!input)throw Error('شرح تغییر را وارد کنید.');const parts=[];
 for(const raw of input.split(/[.!?؟؛;\n]+/)){const w=norm(raw).split(/\s+/);for(let i=0;i<w.length;i+=60){const part=w.slice(i,i+80).join(' ');if(part)parts.push(part);if(i+80>=w.length)break}}
 const active=catalog.topics.filter(t=>t.enabled),hits=new Map();let fallback=false;
 $('status').textContent='در حال بررسی…';$('share').hidden=true;$('results').replaceChildren();
 for(const t of active){const p=parts.find(s=>[t.name,...t.aliases].some(a=>phrase(s,a)));if(p)hits.set(t.id,'عبارت مستقیم · '+p)}
 if($('semantic').checked&&parts.length){try{const {match}=await import('./model.js');for(const [id,e] of await match(parts,active.filter(t=>!hits.has(t.id)),catalog.threshold))hits.set(id,e)}catch(e){fallback=true}}
 const rules=new Map(),rank=w=>['کم','متوسط','زیاد'].indexOf(w.severity);
 for(const t of active.filter(t=>hits.has(t.id))){const d=element('details');d.append(element('summary',t.name),element('p',hits.get(t.id)));$('results').append(d);for(const w of t.warnings){const k=w.area+'\n'+w.text;if(!rules.has(k)||rank(w)>rank(rules.get(k)))rules.set(k,w)}}
 for(const w of [...rules.values()].sort((a,b)=>rank(b)-rank(a))){const l=element('label'),c=element('input');c.type='checkbox';l.append(c,document.createTextNode(' '+[w.severity,w.area,w.text].filter(Boolean).join(' · ')));$('results').append(l)}
 $('status').textContent=(fallback?'مدل در دسترس نبود؛ فقط عبارت‌های مستقیم بررسی شدند. ':'')+(hits.size?rules.size+' هشدار برای بازبینی':'موضوع مرتبطی پیدا نشد.');$('share').hidden=!rules.size;
});
action('share',()=>Syntun.share([$('input').value,...[...$('results').querySelectorAll('label')].map(l=>(l.firstChild.checked?'☑ ':'☐ ')+l.textContent)].join('\n')));
let updateCandidate = null;
let updateToken = '';
function clearUpdate() {
  updateCandidate = null;
  updateToken = '';
  $('install').hidden = true;
}
$('gitKey').oninput = clearUpdate;
window.updateStatus = (text, done) => {
  message(text);
  $('update').disabled = !done;
  $('gitKey').disabled = !done;
};
action('update', async () => {
  clearUpdate();
  const key = $('gitKey').value.trim();
  $('gitKey').value = '';
  message('در حال بررسی آخرین انتشار…');
  const response = await fetch('https://api.github.com/repos/Syntun/Syntun-Change-Gaurd/releases/latest', {
    cache: 'no-store', redirect: 'error', headers: key ? {Authorization: 'Bearer ' + key} : {}
  });
  if (!response.ok) throw Error('بررسی انجام نشد. اینترنت و دسترسی خواندن مخزن خصوصی را بررسی کنید.');
  const release = await response.json();
  const match = /^v([0-9]+)\.([0-9]+)\.([0-9]+)$/.exec(release.tag_name);
  if (!match) throw Error('شمارهٔ انتشار معتبر نیست.');
  const current = (await (await fetch('./version.json')).json()).split('.').map(Number);
  const diff = match.slice(1).map((part,i) => Number(part)-current[i]).find(n => n !== 0) || 0;
  if (diff <= 0) return message('نسخهٔ نصب‌شده به‌روز است.');
  const version = release.tag_name.slice(1);
  const asset = release.assets.find(a => a.name === 'SyntunChangeGuard-' + version + '-android.apk');
  if (!asset || !Number.isSafeInteger(asset.id) || !asset.size || !/^sha256:[a-f0-9]{64}$/.test(asset.digest))
    throw Error('بستهٔ معتبر اندروید پیدا نشد.');
  updateCandidate = {asset, version};
  updateToken = key;
  $('install').hidden = false;
  message('نسخهٔ جدید ' + version + ' آماده است. حجم دانلود ' + Math.ceil(asset.size/1000000) + ' مگابایت');
});
action('install', () => {
  if (!updateCandidate) return;
  const {asset, version} = updateCandidate;
  if (!confirm('نسخهٔ ' + version + ' دانلود و برای نصب آماده شود؟')) return;
  window.updateStatus('در حال دریافت فایل…', false);
  try {
    Installer.install(String(asset.id), asset.digest.slice(7), version, asset.size, updateToken);
  } catch (e) {
    window.updateStatus('نصب‌کننده در دسترس نیست.', true);
  } finally {
    clearUpdate();
  }
});
action('download',()=>Syntun.release());
refresh();$('semantic').checked=localStorage.getItem('semantic')!=='false';const last=localStorage.getItem('server');tab(last?'settings':'review');if(last){$('url').value=last;message('برای ادامه در بانک مشترک دوباره متصل شوید. فهرست شخصی فعال است.')}

action('sample',()=>{$('input').value='امروز امکان انتخاب چند بُعد برای هر ردیف سند رو اضافه کردم.'});

action('backup',()=>Syntun.backup(JSON.stringify(catalog,null,2)));
action('restore',()=>Syntun.restore());
window.restoreCatalog=async json=>{
 if(busy)return;busy=true;
 try{
  const c=JSON.parse(json),ids=new Set();
  const valid=(v,n)=>typeof v==='string'&&v.trim()&&v.length<=n;
  if(c.version!==1||typeof c.threshold!=='number'||!(c.threshold>=.5&&c.threshold<=.99)||!Array.isArray(c.topics)||c.topics.length>500)throw Error('فایل فهرست معتبر نیست.');
  for(const t of c.topics){
   if(!valid(t.id,200)||ids.has(t.id)||!valid(t.name,120)||typeof t.enabled!=='boolean')throw Error('موضوع نامعتبر است.');
   ids.add(t.id);
   for(const [k,n] of [['aliases',200],['examples',1000]])if(!Array.isArray(t[k])||t[k].length>100||!t[k].every(s=>valid(s,n)))throw Error('نمونه‌ها معتبر نیستند.');
   if(!Array.isArray(t.warnings)||t.warnings.length>200||!t.warnings.every(w=>valid(w.text,2000)&&typeof w.area==='string'&&w.area.length<=200&&['کم','متوسط','زیاد'].includes(w.severity)))throw Error('هشدار نامعتبر است.');
  }
  if(confirm('فهرست '+(network?'مشترک شبکه':'شخصی گوشی')+' با فایل انتخاب‌شده جایگزین شود؟'))await save(c);
 }catch(e){message(e.message)}finally{busy=false}
};
