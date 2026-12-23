'use strict'
const $=s=>document.querySelector(s),all=s=>[...document.querySelectorAll(s)]
const bridge=window.chrome?.webview
const engines=[
  ['G','Поиск в Google','https://www.google.com/search','q'],
  ['Я','Поиск в Яндексе','https://ya.ru/search/','text'],
  ['D','Поиск в DuckDuckGo','https://duckduckgo.com/','q'],
  ['b','Поиск в Bing','https://www.bing.com/search','q']
]
function useEngine(index){
  if(!Number.isInteger(index)||!engines[index])index=0
  const [mark,hint,url,param]=engines[index]
  $('#provider').selectedIndex=index
  $('#engineMark').dataset.engine=index;$('#engineMark').textContent=mark
  $('#search').action=url
  $('#query').name=param;$('#query').placeholder=hint;$('#query').setAttribute('aria-label',hint)
}
$('#provider').onchange=e=>{
  const index=e.target.selectedIndex
  useEngine(index)
  if(bridge)post('engine:'+index)
  else save('engine',index)
  $('#query').focus()
}
$('#erase').onclick=()=>{$('#query').value='';$('#query').focus()}
$('#search').onsubmit=e=>{
  const field=$('#query')
  field.value=field.value.trim()
  if(!field.value){e.preventDefault();field.focus()}
}
function post(s){
  if(bridge){bridge.postMessage(s);return}
  if(s.startsWith('links:')){save('links',s==='links:1');$('nav').hidden=s!=='links:1'}
  if(s.startsWith('theme:'))save('accent',accent)
}
function read(key,fallback){
  try{return JSON.parse(localStorage.getItem('melan.'+key))??fallback}catch{return fallback}
}
function save(key,value){
  try{localStorage.setItem('melan.'+key,JSON.stringify(value))}
  catch{$('#help').textContent='Нет места для сохранения настроек.'}
}
const themes=[['Полярное сияние','#bba6ff','#62eeff','#643fff'],['Закат','#ffc192','#ff709b','#cc324b'],['Лагуна','#84f1d4','#65baff','#008884']]
const scenes={samurai:'Самурай',fjord:'Северное сияние',city:'Город на закате',orbit:'Орбита',waves:'Волны',solid:'Графит'}
const cv=$('canvas'),dialog=$('#custom')
let accent=0,scene='',simple=false,paintId=0,objectURL='',thumbURLs=[],rate=3000
const savedScene=()=>read('scene','samurai')
function waves(){
  if(scene!=='waves'||simple||document.hidden){cv.width=1;cv.height=1;return}
  const scale=Math.min(devicePixelRatio,Math.sqrt(2304000/Math.max(1,innerWidth*innerHeight)))
  const w=cv.width=Math.max(1,Math.floor(innerWidth*scale)),h=cv.height=Math.max(1,Math.floor(innerHeight*scale))
  const [,a,b,c]=themes[accent],ctx=cv.getContext('2d')
  ctx.scale(w,h);ctx.fillStyle='#ffffff60'
  for(let j=1;j<220;j++)ctx.fillRect((j*.61803)%1,(j*j*.3721)%1,1.3/w,1.3/h)
  const grad=ctx.createLinearGradient(0,0,1,0);[b,c,a,c,b].forEach((v,j)=>grad.addColorStop(j/4,v))
  ctx.strokeStyle=grad;ctx.lineWidth=1.2/h;ctx.globalCompositeOperation='lighter'
  for(let j=0;j<175;j++){
    const t=j/175;ctx.globalAlpha=.04+.27*Math.pow(Math.sin(t*7),8)
    ctx.beginPath();ctx.moveTo(-.1,.38+t*.56);ctx.bezierCurveTo(.26,.46+t*.88,.58,1.52-t*.8,1.1,.24+t*.66);ctx.stroke()
  }
}
let resizeTimer
onresize=()=>{if(scene==='waves'){clearTimeout(resizeTimer);resizeTimer=setTimeout(waves,120)}}
function applyAccent(index){
  accent=themes[index]?index:0
  const [,a,b,c]=themes[accent]
  for(const [key,value] of Object.entries({a,b,c}))document.body.style.setProperty('--'+key,value)
  all('#palette button').forEach((el,i)=>el.setAttribute('aria-pressed',i===accent))
  if(scene==='waves')waves()
}
themes.forEach(([name,a,b],i)=>{
  const el=document.createElement('button');el.title=name;el.setAttribute('aria-label',name)
  el.style.cssText='--x:'+b+';--y:'+a
  el.onclick=()=>{applyAccent(i);post('theme:'+i)}
  $('#palette').append(el)
})
// Wallpaper files stay in the local home page's IndexedDB. Other origins cannot
// access it. Keep thumbnails separate so the gallery never reads every full image.
let database
function db(){
  if(!database)database=new Promise((resolve,reject)=>{
    const request=indexedDB.open('melan-pictures',1)
    request.onupgradeneeded=()=>{for(const n of ['images','thumbs'])request.result.createObjectStore(n)}
    request.onsuccess=()=>{const store=request.result;store.onversionchange=()=>{store.close();database=null};resolve(store)}
    request.onerror=()=>reject(request.error)
  })
  return database
}
async function lookup(store,method,key){
  const connection=await db()
  return new Promise((resolve,reject)=>{
    const list=connection.transaction(store).objectStore(store)
    const request=key===undefined?list[method]():list[method](key)
    request.onsuccess=()=>resolve(request.result);request.onerror=()=>reject(request.error)
  })
}
async function writeImage(id,image,thumb){
  const connection=await db()
  return new Promise((resolve,reject)=>{
    const tx=connection.transaction(['images','thumbs'],'readwrite')
    if(image){tx.objectStore('images').put(image,id);tx.objectStore('thumbs').put({id,thumb},id)}
    else{tx.objectStore('images').delete(id);tx.objectStore('thumbs').delete(id)}
    tx.oncomplete=resolve;tx.onabort=()=>reject(tx.error)
  })
}
function scaled(bitmap,max){
  const scale=Math.min(1,max/Math.max(bitmap.width,bitmap.height))
  const surface=document.createElement('canvas')
  surface.width=Math.max(1,Math.round(bitmap.width*scale));surface.height=Math.max(1,Math.round(bitmap.height*scale))
  const ctx=surface.getContext('2d',{alpha:false})
  ctx.fillStyle='#11141c';ctx.fillRect(0,0,surface.width,surface.height)
  ctx.drawImage(bitmap,0,0,surface.width,surface.height)
  return new Promise((resolve,reject)=>surface.toBlob(blob=>{
    surface.width=1;surface.height=1
    if(blob)resolve(blob);else reject(new Error('image'))
  },'image/jpeg',.91))
}
async function addPictures(files){
  const upload=$('#upload'),help=$('#help')
  if(!files.length || upload.disabled)return
  upload.disabled=true
  let last='',failed=0
  try{
    for(const file of files){
      let bitmap
      try{
        if(file.size>20*1024*1024 || !/^image\/(jpeg|png|webp)$/.test(file.type))throw new Error('format')
        help.textContent='Подготовка обоев…'
        bitmap=await createImageBitmap(file)
        const key='mine-'+crypto.randomUUID()
        const image=await scaled(bitmap,2560),thumb=await scaled(bitmap,340)
        await writeImage(key,image,thumb)
        last=key
      }catch{failed++}finally{if(bitmap)bitmap.close()}
    }
    if(last){await choose(last);await gallery()}
    help.textContent=failed?'Не удалось добавить файлов · '+failed+'. Проверьте формат, размер и свободное место.':'Сохранено на этом компьютере · '+files.length
  }finally{upload.disabled=false}
}
$('#upload').onclick=()=>$('#files').click()
$('#files').onchange=e=>{const files=Array.from(e.target.files);e.target.value='';addPictures(files)}
function applyDim(value){
  $('#dim').value=value;$('#percent').textContent=value+'%'
  document.body.style.setProperty('--dim',value/100)
}
$('#dim').oninput=e=>applyDim(Number(e.target.value))
$('#dim').onchange=e=>save('dim',Number(e.target.value))
function mark(){
  all('.picture').forEach(el=>{
    const active=el.dataset.id===scene
    el.classList.toggle('chosen',active);el.setAttribute('aria-pressed',active)
  })
}
async function paint(id){
  const token=++paintId
  let url='',custom=id.startsWith('mine-')
  if(custom){
    let blob
    try{blob=await lookup('images','get',id)}catch{}
    if(token!==paintId)return
    if(!blob){id='samurai';custom=false}
    else url=URL.createObjectURL(blob)
  }
  if(!custom && !Object.hasOwn(scenes,id))id='samurai'
  const photo=id!=='waves' && id!=='solid'
  if(!custom && photo)url='scene/'+id+(bridge?'':'.jpg')
  if(objectURL)URL.revokeObjectURL(objectURL)
  objectURL=custom?url:''
  scene=id
  document.body.classList.toggle('photo',photo);document.body.classList.toggle('samurai',id==='samurai')
  $('#theme').textContent=custom?'МОИ ОБОИ':scenes[id].toUpperCase()
  $('#wall').style.backgroundImage=url?'url("'+url+'")':'none'
  $('.sky').hidden=id!=='waves';cv.hidden=id!=='waves'
  $('#veil').hidden=!photo
  mark();waves()
}
async function choose(id){
  $('#shuffle').checked=false;save('shuffle',false)
  save('scene',id);await paint(id)
}
async function initialScene(){
  const random=$('#shuffle').checked=read('shuffle',false)
  if(!random)return paint(savedScene())
  let keys=['samurai','fjord','city','orbit']
  try{keys=keys.concat(await lookup('thumbs','getAllKeys'))}catch{}
  if(!scene)paint(keys[Math.floor(Math.random()*keys.length)])
}
$('#shuffle').onchange=e=>{save('shuffle',e.target.checked);if(!e.target.checked)save('scene',scene)}
let galleryVersion=0
function clearGallery(){
  galleryVersion++
  for(const url of thumbURLs)URL.revokeObjectURL(url)
  thumbURLs=[];$('#gallery').replaceChildren()
}
function tile(id,name,url,custom=false){
  const wrap=document.createElement('div'),b=document.createElement('button'),title=document.createElement('span')
  wrap.className='tile';b.className='picture';b.dataset.id=id;b.onclick=()=>choose(id)
  if(url){
    const img=new Image();img.src=url;img.alt='';b.append(img)
  }else{
    const art=document.createElement('i');art.className='art '+id;b.append(art)
  }
  title.textContent=name;b.append(title);wrap.append(b)
  if(custom){
    const remove=document.createElement('button');remove.textContent='×';remove.className='remove'
    remove.setAttribute('aria-label','Удалить '+name);remove.title='Удалить из галереи'
    remove.onclick=async()=>{
      if(!confirm('Убрать эти обои из галереи Melan? Исходный файл сохранится.'))return
      await writeImage(id,null,null)
      if(scene===id || savedScene()===id)await choose('samurai')
      save('removed',id);await gallery()
    }
    wrap.append(remove)
  }
  $('#gallery').append(wrap)
}
async function gallery(){
  clearGallery()
  if(!dialog.open)return
  const token=galleryVersion
  for(const [id,name] of Object.entries(scenes))tile(id,name,['solid','waves'].includes(id)?null:'scene/'+id+'-sm'+(bridge?'':'.jpg'))
  mark()
  let mine=[]
  try{mine=await lookup('thumbs','getAll')}catch{$('#help').textContent='Память для своих обоев недоступна.'}
  if(token!==galleryVersion)return
  mine.forEach(({id,thumb},i)=>{
    const url=URL.createObjectURL(thumb);thumbURLs.push(url)
    tile(id,'Мои обои '+(i+1),url,true)
  })
  mark()
}
function showPane(wall){
  $('#wallPane').hidden=!wall;$('#widgetPane').hidden=wall
  $('#tabWall').classList.toggle('on',wall);$('#tabWidgets').classList.toggle('on',!wall)
  dialog.scrollTop=0
}
function customize(){
  if(!dialog.open)dialog.showModal()
  showPane(true);gallery()
}
$('#customize').onclick=customize
$('#close').onclick=()=>dialog.close()
dialog.onclose=clearGallery
dialog.onclick=e=>{
  if(e.target!==dialog)return
  const rect=dialog.getBoundingClientRect()
  if(e.clientX<rect.left||e.clientX>rect.right||e.clientY<rect.top||e.clientY>rect.bottom)dialog.close()
}
$('#tabWall').onclick=()=>showPane(true)
$('#tabWidgets').onclick=()=>showPane(false)
$('#more').onclick=()=>post('settings')

// Each meter has a bounded history. A hidden tab does not sample the machine.
const controls=[$('#showCpu'),$('#showGpu'),$('#showRam')]
const meters=all('#meters article').map((card,i)=>{
  const output=card.querySelector('output'),samples=[]
  card.insertAdjacentHTML('beforeend','<svg class="chart" viewBox="0 0 144 58" preserveAspectRatio="none" aria-hidden="true"><defs><linearGradient id="fill'+i+'" x2="0" y2="1"><stop stop-opacity=".36"/><stop offset="1" stop-opacity=".01"/></linearGradient></defs><line x2="144" y1="5" y2="5"/><line x2="144" y1="29" y2="29"/><line x2="144" y1="53" y2="53"/><polygon fill="url(#fill'+i+')"/><polyline/><circle r="0"/></svg>')
  const line=card.querySelector('polyline'),fill=card.querySelector('polygon'),dot=card.querySelector('circle')
  let previous=0
  return value=>{
    if(card.hidden)return
    const now=Date.now()
    if(now-previous>rate*2.5 || value===null)samples.length=0
    previous=now
    if(value===null){output.textContent='—';line.removeAttribute('points');fill.removeAttribute('points');dot.setAttribute('r',0);return}
    output.innerHTML=value+'<span>%</span>'
    samples.push(53-value*.48)
    if(samples.length>25)samples.shift()
    const start=144-(samples.length-1)*6,points=samples.map((v,j)=>(start+j*6)+','+v).join(' ')
    line.setAttribute('points',points);fill.setAttribute('points',start+',57 '+points+' 144,57')
    dot.setAttribute('cx',144);dot.setAttribute('cy',samples.at(-1));dot.setAttribute('r',3)
  }
})
window.updateLoad=values=>meters.forEach((meter,i)=>meter(values[i]))
controls.forEach(c=>c.onchange=()=>post('meters:'+controls.reduce((v,b,i)=>v|(b.checked?1<<i:0),0)))
$('#links').onchange=e=>post('links:'+Number(e.target.checked))

let monthOffset=0,clockTimer,focusTimer
function calendar(){
  if($('#calendar').hidden)return
  const now=new Date(),date=new Date(now.getFullYear(),now.getMonth()+monthOffset,1)
  const total=new Date(date.getFullYear(),date.getMonth()+1,0).getDate()
  $('#month').textContent=date.toLocaleDateString('ru',{month:'long',year:'numeric'})
  const days=$('#days');days.replaceChildren()
  for(const day of ['Пн','Вт','Ср','Чт','Пт','Сб','Вс']){
    const el=document.createElement('span');el.className='day';el.textContent=day;days.append(el)
  }
  for(let i=1;i<=total;i++){
    const el=document.createElement('span');el.textContent=i
    if(i===1)el.style.gridColumn=String(1+(date.getDay()+6)%7)
    if(monthOffset===0 && i===now.getDate())el.className='today'
    days.append(el)
  }
}
$('#prev').onclick=()=>{monthOffset--;calendar()}
$('#next').onclick=()=>{monthOffset++;calendar()}
function clock(){
  clearTimeout(clockTimer)
  if(document.hidden)return
  const now=new Date()
  $('time').textContent=now.toLocaleTimeString('ru',{hour:'2-digit',minute:'2-digit'})
  $('#hero p').textContent=now.toLocaleDateString('ru',{weekday:'long',day:'numeric',month:'long'})
  $('#zone').textContent=Intl.DateTimeFormat().resolvedOptions().timeZone.split('/').pop().replaceAll('_',' ').toUpperCase()
  if(!now.getHours() && !now.getMinutes())calendar()
  clockTimer=setTimeout(clock,60030-Date.now()%60000)
}
let timer=read('focus',{end:0,left:1500})
function remaining(){return timer.end?Math.max(0,Math.ceil((timer.end-Date.now())/1000)):timer.left}
function countdown(){
  clearTimeout(focusTimer)
  if(document.hidden || $('#timer').hidden)return
  const t=remaining()
  $('#focus').textContent=t?[Math.floor(t/60),t%60].map(v=>String(v).padStart(2,'0')).join(':'):'Готово'
  $('#start').textContent=t && timer.end?'Пауза':t>0 && t<1500?'Продолжить':'Начать'
  if(t>0 && timer.end)focusTimer=setTimeout(countdown,Math.max(100,Math.min(1000,timer.end-Date.now()-(t-1)*1000+12)))
}
function setFocus(end,left){timer={end,left};save('focus',timer);countdown()}
$('#start').onclick=()=>{
  const t=remaining()
  if(timer.end && t)setFocus(0,t)
  else setFocus(Date.now()+(t||1500)*1000,t||1500)
}
$('#reset').onclick=()=>setFocus(0,1500)
$('#memo').value=read('note','')
$('#memo').oninput=e=>save('note',e.target.value)
let tasks=read('tasks',[])
function drawTasks(){
  $('#tasks').replaceChildren()
  $('#todoCount').textContent=tasks.filter(t=>t.done).length+' / '+tasks.length
  for(const t of tasks){
    const row=document.createElement('div'),mark=document.createElement('input'),label=document.createElement('span'),del=document.createElement('button')
    mark.type='checkbox';mark.checked=t.done;label.textContent=t.text
    mark.setAttribute('aria-label',t.text);del.textContent='×';del.title='Удалить задачу'
    mark.onchange=()=>{t.done=mark.checked;save('tasks',tasks);drawTasks()}
    del.onclick=()=>{tasks=tasks.filter(item=>item!==t);save('tasks',tasks);drawTasks()}
    row.append(mark,label,del);$('#tasks').append(row)
  }
}
$('#taskAdd').onclick=()=>{
  const field=$('#taskText'),text=field.value.trim()
  if(!text)return
  tasks.unshift({text,done:false});field.value='';save('tasks',tasks);drawTasks();field.focus()
}
$('#taskText').onkeydown=e=>{if(e.key==='Enter')$('#taskAdd').click()}
drawTasks()
const city=$('#city')
for(const [zone,name] of Object.entries({'Europe/London':'Лондон','Europe/Moscow':'Москва','Asia/Yekaterinburg':'Екатеринбург','Asia/Novosibirsk':'Новосибирск','Asia/Vladivostok':'Владивосток','Europe/Berlin':'Берлин','Asia/Tbilisi':'Тбилиси','Asia/Almaty':'Алматы','Asia/Dubai':'Дубай','Asia/Tokyo':'Токио','Asia/Shanghai':'Шанхай','America/New_York':'Нью-Йорк','America/Los_Angeles':'Лос-Анджелес','Australia/Sydney':'Сидней'}))city.add(new Option(name,zone))
city.value=read('city','Europe/London')
let worldTick
function worldClock(){
  clearTimeout(worldTick)
  if(document.hidden||$('#world').hidden)return
  const d=new Date(),timeZone=city.value||'Europe/London'
  $('#worldTime').textContent=d.toLocaleTimeString('ru-RU',{timeZone,hour:'2-digit',minute:'2-digit'})
  $('#worldDate').textContent=d.toLocaleDateString('ru-RU',{timeZone,weekday:'short',day:'numeric',month:'long'})
  worldTick=setTimeout(worldClock,60010-Date.now()%60000)
}
city.onchange=()=>{save('city',city.value);worldClock()}
document.addEventListener('visibilitychange',worldClock)
function calculate(source){
  const s=source.replace(/\s+/g,'').replaceAll(',','.').replaceAll('×','*').replaceAll('÷','/').replaceAll('−','-')
  let i=0
  function atom(){
    if(s[i]==='-'){i++;return -atom()}
    if(s[i]==='('){i++;const a=sum();if(s[i++]!==')')throw Error();return a}
    const token=s.slice(i).match(/^(?:\d+\.?\d*|\.\d+)/)
    if(!token)throw Error()
    i+=token[0].length;return Number(token[0])
  }
  function product(){let x=atom();while(s[i]==='*'||s[i]==='/')x=s[i++]==='*'?x*atom():x/atom();return x}
  function sum(){let x=product();while(s[i]==='+'||s[i]==='-')x=s[i++]==='+'?x+product():x-product();return x}
  const result=sum()
  if(i!==s.length||!Number.isFinite(result))throw Error()
  return String(Number(result.toPrecision(12))).replace('.',',')
}
const expression=$('#expression')
function compute(commit=false){
  try{const answer=calculate(expression.value||'0');$('#answer').textContent=answer;if(commit)expression.value=answer}
  catch{$('#answer').textContent=commit?'Ошибка':'…'}
}
expression.oninput=()=>compute()
expression.onkeydown=e=>{if(e.key==='Enter')compute(true)}
for(const op of ['C','+','−','×','÷','=']){
  const b=document.createElement('button');b.textContent=op
  b.onclick=()=>{if(op==='C')expression.value='';else if(op!=='='&&expression.value.length<80)expression.setRangeText(op,expression.selectionStart,expression.selectionEnd,'end');compute(op==='=');expression.focus()}
  $('#operations').append(b)
}
const widgets={Clock:'hero',Notes:'notes',Timer:'timer',Calendar:'calendar',Tasks:'todo',Calc:'calc',World:'world'}
function widgetLayout(){
  for(const [name,id] of Object.entries(widgets)){
    const active=read('show'+name,name==='Clock')
    $('#'+id).hidden=!active;$('#show'+name).checked=active
  }
  $('#extras').hidden=all('#extras article').every(card=>card.hidden)
  calendar();countdown();worldClock()
}
for(const name of Object.keys(widgets)){
  $('#show'+name).onchange=e=>{save('show'+name,e.target.checked);widgetLayout()}
}
const tiles=all('#hero,#search,main nav,#meters article,#extras article')
let editingTiles=false,positions={},storedPositions='',dragTile
function renderTiles(){
  const vw=document.documentElement.clientWidth,vh=innerHeight
  for(const [i,tile] of tiles.entries()){
    tile.style.transform=''
    const spec=positions[i]
    if(!Array.isArray(spec)||spec.length!==3||!spec.every(Number.isFinite)||!tile.offsetWidth)continue
    const r=tile.getBoundingClientRect()
    const scale=Math.min(1.8,Math.max(.55,spec[2]),(vw-20)/r.width)
    const dx=Math.max(10+r.width*scale/2,Math.min(vw-10-r.width*scale/2,spec[0]*vw))
    const dy=Math.max(10+r.height*scale/2,Math.min(Math.max(document.body.offsetHeight,vh)-12-r.height*scale/2,spec[1]*vh))
    tile.style.transform='translate('+(dx-r.left-r.width/2)+'px,'+(dy-r.top-scrollY-r.height/2)+'px) scale('+scale+')'
  }
}
function loadPositions(raw){
  if(editingTiles)return
  storedPositions=raw||''
  try{positions=JSON.parse(storedPositions)||{}}catch{positions={}}
  renderTiles()
}
tiles.forEach((tile,i)=>{
  tile.classList.add('tile')
  tile.addEventListener('pointerdown',e=>{
    if(!editingTiles||e.button!==0)return
    e.preventDefault()
    const r=tile.getBoundingClientRect()
    dragTile={tile,x:e.clientX,y:e.clientY,cx:r.left+r.width/2,cy:r.top+r.height/2+scrollY,
      w:r.width,h:r.height,scale:r.width/tile.offsetWidth,resize:e.clientX>r.right-26&&e.clientY>r.bottom-26}
    tile.classList.add('moving');tile.setPointerCapture(e.pointerId)
  })
  tile.addEventListener('pointermove',e=>{
    const d=dragTile
    if(!editingTiles||d?.tile!==tile)return
    const x=e.clientX-d.x,y=e.clientY-d.y
    const factor=d.resize?Math.max(.55/d.scale,Math.min(1.8/d.scale,1+(x*d.w+y*d.h)/(d.w*d.w+d.h*d.h))):1
    positions[i]=[(d.cx+(d.resize?d.w*(factor-1)/2:x))/document.documentElement.clientWidth,
                  (d.cy+(d.resize?d.h*(factor-1)/2:y))/innerHeight,d.scale*factor]
    renderTiles()
  })
  tile.addEventListener('lostpointercapture',()=>{tile.classList.remove('moving');dragTile=null})
  tile.addEventListener('click',e=>{if(editingTiles){e.preventDefault();e.stopImmediatePropagation()}},true)
})
$('#arrange').onclick=()=>{
  $('#custom').close();editingTiles=true;document.body.classList.add('arranging')
  $('#layoutBar').hidden=false;$('#doneLayout').focus({preventScroll:true});renderTiles()
}
function finishLayout(commit){
  if(!editingTiles)return
  editingTiles=false;dragTile=null;document.body.classList.remove('arranging');$('#layoutBar').hidden=true
  if(commit){
    storedPositions=JSON.stringify(positions)
    if(bridge)post('layout:'+storedPositions);else save('layout',storedPositions)
  }
  loadPositions(storedPositions)
}
$('#resetLayout').onclick=()=>{positions={};renderTiles()}
$('#cancelLayout').onclick=()=>finishLayout(false)
$('#doneLayout').onclick=()=>finishLayout(true)
window.addEventListener('keydown',e=>{if(editingTiles&&e.key==='Escape')finishLayout(false)})
window.addEventListener('resize',renderTiles)
new ResizeObserver(renderTiles).observe($('main'))
if(!bridge)loadPositions(read('layout',''))
let sleepTimer
document.addEventListener('visibilitychange',()=>{
  clearTimeout(sleepTimer)
  if(document.hidden)sleepTimer=setTimeout(()=>document.body.classList.add('sleeping'),10000)
  else document.body.classList.remove('sleeping')
  clock();countdown()
  if(scene==='waves')waves()
  if(!document.hidden)calendar()
})
window.addEventListener('storage',e=>{
  if(e.key==='melan.tasks'){tasks=read('tasks',[]);drawTasks()}
  if(e.key==='melan.city'){city.value=read('city','Europe/London');worldClock()}
  if(e.key==='melan.scene')paint(savedScene())
  if(e.key==='melan.dim')applyDim(read('dim',30))
  if(e.key==='melan.shuffle')$('#shuffle').checked=read('shuffle',false)
  if(e.key==='melan.removed' && read('removed','')===scene)paint('samurai')
  if(e.key==='melan.note')$('#memo').value=read('note','')
  if(e.key==='melan.focus'){timer=read('focus',{end:0,left:1500});countdown()}
  if(e.key?.startsWith('melan.show'))widgetLayout()
})
bridge?.addEventListener('message',e=>{
  if(e.data.kind==='customize'){customize();return}
  if(e.data.kind!=='home')return
  const p=e.data.preferences
  rate=[1500,3000,6000][p.SampleRate]
  const changed=simple!==p.SimpleEffects
  simple=p.SimpleEffects;document.body.classList.toggle('simple',simple)
  $('#meters').hidden=!p.Widgets
  all('#meters article').forEach((el,i)=>{
    controls[i].checked=p.Widgets && Boolean(p.Meters&(1<<i));el.hidden=!controls[i].checked
  })
  $('nav').hidden=!p.Shortcuts;$('#links').checked=p.Shortcuts
  loadPositions(p.WidgetPositions)
  useEngine(p.Engine)
  if(p.Theme>=0 && p.Theme!==accent)applyAccent(p.Theme)
  else if(changed)waves()
  if(p.Theme<0)post('theme:'+accent)
})
if(!bridge){
  useEngine(read('engine',0))
  simple=true;document.body.classList.add('lite','simple')
  $('#meters').hidden=true
  $('#links').checked=read('links',true);$('nav').hidden=!$('#links').checked
}
clock();widgetLayout();applyDim(read('dim',30));applyAccent(bridge?0:read('accent',0));initialScene()
post('ready')
