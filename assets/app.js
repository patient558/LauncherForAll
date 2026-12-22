
'use strict'
const $=s=>document.querySelector(s), $$=s=>Array.from(document.querySelectorAll(s))
const esc=value=>String(value??'').replace(/[&<>"']/g,x=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[x]))
const fmt=n=>n.toLocaleString('ru-RU',{maximumFractionDigits:1})
const size=n=>!n?'Размер уточняется':n<1e6?fmt(n/1000)+' КБ':n<1e9?fmt(n/1e6)+' МБ':fmt(n/1e9)+' ГБ'
const btn=(id,label,k='',cls='control')=>`<button id="${id}" class="${cls}">${k?icon(k,16):''}${esc(label)}</button>`
const wait=t=>`<div class="wait">${icon('loader-circle')}${esc(t)}</div>`
const select=(id,label,options,selected='')=>`<label class="field">${esc(label)}<select id="${id}">${options.map(([val,name])=>`<option value="${esc(val)}" ${selected===val?'selected':''}>${esc(name)}</option>`).join('')}</select></label>`
const tick=(id,label,on=false)=>`<label class="tick"><input id="${id}" type="checkbox" ${on?'checked':''}>${esc(label)}</label>`
const empty=(k,t,extra='')=>`<div class="empty">${icon(k,36)}${esc(t)}${extra}</div>`
const dlg=$('dialog'), search=$('input[type=search]'),content=$('#content')
const categories=[['globe','Браузеры'],['message-circle','Общение'],['play','Мультимедиа'],['wrench','Утилиты'],['briefcase-business','Работа'],['code-xml','Разработка'],['gamepad-2','Игры'],['shield-check','Безопасность']]
const navigation=[['layout-grid','Каталог'],['star','Избранное'],['download','Загрузки'],['cloud-download','По ссылке'],...categories]
const bridge=window.chrome.webview, pending=new Map(),jobs=[],byId=new Map()
let seq=0,sys,prefs,apps=[],page='Каталог',limit=48,filters={},toastTimer,queueBusy=false,indexStatus='Загрузка каталога WinGet…',dialogNumber=0
function call(op,fields={}){
    return new Promise((resolve,reject)=>{
        const n=++seq
        pending.set(n,{resolve,reject})
        bridge.postMessage({n,op,...fields})
    })
}
function showWindowState(maximized){
    const b=$('#maximize')
    b.classList.toggle('restore',maximized)
    b.title=maximized?'Восстановить':'Развернуть'
    b.setAttribute('aria-label',b.title)
}
const windowCommand=id=>call('window',{id})
$('#minimize').onclick=()=>windowCommand('minimize')
$('#maximize').onclick=()=>windowCommand('maximize')
$('#closeWindow').onclick=()=>windowCommand('close')
bridge.addEventListener('message',({data:m})=>{
    if('maximized' in m)return showWindowState(m.maximized)
    if(m.stage){
        const j=jobs.find(j=>j.p.token===m.token)
        if(j){Object.assign(j,m);if(page==='Загрузки')downloads()}
    }else if(pending.has(m.n)){
        const p=pending.get(m.n)
        pending.delete(m.n)
        if(m.error)p.reject(new Error(m.error));else p.resolve(m.result)
    }
})
function toast(t){
    $('#toast').textContent=t;$('#toast').hidden=false
    clearTimeout(toastTimer);toastTimer=setTimeout(()=>$('#toast').hidden=true,4100)
}
window.onunhandledrejection=e=>toast(e.reason.message)
function modal(title,body){
    dlg.innerHTML=`<div class="dialog-top"><h2>${esc(title)}</h2>${btn('close','','x','close')}</div>`+body
    $('#close').title='Закрыть'
    $('#close').onclick=()=>dlg.close()
    if(!dlg.open)dlg.showModal()
    watchBadges()
    dlg.scrollTop=0
    return ++dialogNumber
}
function current(n){return dlg.open&&dialogNumber===n}
function save(){return call('save',{prefs}).catch(e=>toast('Настройки не сохранены. '+e.message))}
function theme(){
    const dark=prefs.theme==='dark'||prefs.theme==='system'&&matchMedia('(prefers-color-scheme: dark)').matches
    document.documentElement.classList.toggle('dark',dark)
    $('#theme').innerHTML=icon(dark?'sun':'moon')
    call('caption',{dark})
}
const isUrl=s=>/^https:\/\//i.test(s)
const fileName=s=>{try{return decodeURIComponent(new URL(s).pathname.split('/').filter(Boolean).pop()||new URL(s).hostname)}catch{return s}}
function info(id){
    if(isUrl(id)){
        const uri=new URL(id)
        const known=sys.apps.find(a=>a.sources.some(prefix=>(id+'/').startsWith('https://'+prefix)))
        const name=known?.name||(uri.hostname==='github.com'?uri.pathname.split('/')[2]:fileName(id))||uri.hostname
        return {id,name,key:known?.key,cat:'По ссылке'}
    }
    return byId.get(id.toLowerCase())||{name:id,id,cat:'WinGet'}
}
const fav=id=>prefs.favorites.includes(id)
function star(id){return `<button title="${fav(id)?'Удалить из избранного':'В избранное'}" class="star ${fav(id)?'on':''}" aria-pressed="${fav(id)}">${icon('star',18)}</button>`}
function toggle(id){
    if(fav(id))prefs.favorites=prefs.favorites.filter(v=>v!==id)
    else if(prefs.favorites.length<500)prefs.favorites.push(id)
    else return toast('В списке уже 500 записей')
    save();render()
}
const groupSets=Object.fromEntries(Object.entries(groupIds).map(([k,arr])=>[k,new Set(arr)]))
function inCategory(a,category){
    if(category==='WinGet')return !a.key&&!Object.values(groupSets).some(g=>g.has(a.id.toLowerCase()))
    return a.key?a.cat===category:groupSets[category]?.has(a.id.toLowerCase())
}

const rankById=new Map(popularIds.map((id,i)=>[id,i]))
rankById.set('nvidia.nvidiaapp',11.5)
rankById.set('amd.adrenalin',24.5)
rankById.set('nvidia.broadcast',58.5)
const rankValue=a=>rankById.get(a.id.toLowerCase())??(bundledIcons[a.id.toLowerCase()]?5000:remoteIcons[a.id.toLowerCase()]?6000:familyIcons[a.id.toLowerCase()]?7000:8000)
const popularSort=(a,b)=>rankValue(a)-rankValue(b)||a.name.localeCompare(b.name,'ru')

const iconCache=new Map(), failures=new Map(), activeIcons=new Map(), pendingImages=new Map()
const visibleBadges=new Set(), needsHint=new Set()
let iconTimer=0
function requestImage(src,k){
    if(pendingImages.has(src)){
        const request=pendingImages.get(src)
        request.ids.add(k)
        return request.result
    }
    const request={ids:new Set([k])}
    const result=new Promise(resolve=>{
        const img=new Image()
        img.referrerPolicy='no-referrer'
        const finish=ok=>{
            clearTimeout(timer)
            img.onerror=img.onload=null
            if(!ok)img.removeAttribute('src')
            resolve(ok?img:null)
        }
        request.cancel=()=>finish(false)
        const timer=setTimeout(request.cancel,2500)
        img.onload=()=>finish(img.naturalWidth>8)
        img.onerror=()=>finish(false)
        img.src=src
    }).finally(()=>pendingImages.delete(src))
    request.result=result
    pendingImages.set(src,request)
    return result
}
function wanted(k){
    return prefs.icons&&Array.from(visibleBadges).some(el=>el.isConnected&&el.dataset.badge.toLowerCase()===k)
}
function paintIcon(el,img){
    const copy=img.cloneNode()
    copy.className='app-icon'
    copy.alt=''
    el.replaceWith(copy)
    observeIcons.unobserve(el)
    visibleBadges.delete(el)
}
async function loadBadge(id,k,hint){
    let sources=remoteIcons[k]||[]
    if(hint){
        const host=await call('icon',{id}).catch(()=>null)
        if(!wanted(k))return
        sources=host&&/^[a-z0-9.-]+$/i.test(host)?['https://icons.duckduckgo.com/ip3/'+host+'.ico']:[]
    }
    for(const src of sources){
        if(!wanted(k))return
        const img=await requestImage(src,k)
        if(!img)continue
        if(!prefs.icons)return
        iconCache.set(k,img)
        if(iconCache.size>350)iconCache.delete(iconCache.keys().next().value)
        for(const el of visibleBadges)
            if(el.isConnected&&el.dataset.badge.toLowerCase()===k)paintIcon(el,img)
        return
    }
    if(!wanted(k))return
    if(!hint)needsHint.add(k)
    else failures.set(k,Date.now()+180000)
}
// Web images and WinGet metadata have independent concurrency limits.
// Rebuild the priority order from live elements, never from a previous search.
function processIcons(){
    for(const [k,hint] of activeIcons)
        if(hint&&!wanted(k))call('cancelIcon',{id:k}).catch(()=>{})
    for(const request of pendingImages.values())
        if(!Array.from(request.ids).some(wanted))request.cancel()
    if(!prefs.icons)return
    let direct=8,hints=3
    for(const hint of activeIcons.values())if(hint)hints--;else direct--
    const items=[]
    for(const el of visibleBadges){
        if(!el.isConnected||el.closest('dialog:not([open])')){visibleBadges.delete(el);continue}
        const id=el.dataset.badge,k=id.toLowerCase()
        if(iconCache.has(k)){paintIcon(el,iconCache.get(k));continue}
        if(isUrl(id)||activeIcons.has(k)||failures.get(k)>Date.now())continue
        const rect=el.getBoundingClientRect()
        const inView=rect.top<innerHeight&&rect.bottom>0
        items.push({id,k,priority:(el.closest('dialog')?0:1)+(inView?0:2),top:rect.top})
    }
    items.sort((a,b)=>a.priority-b.priority||a.top-b.top)
    for(const {id,k,priority} of items){
        if(activeIcons.has(k))continue
        const hint=needsHint.has(k)||!remoteIcons[k]?.length
        if(hint ? hints<=0||priority>1 : direct<=0)continue
        if(hint)hints--;else direct--
        activeIcons.set(k,hint)
        loadBadge(id,k,hint).finally(()=>{activeIcons.delete(k);scheduleIcons()})
    }
}
function scheduleIcons(delay=0){
    clearTimeout(iconTimer)
    iconTimer=setTimeout(processIcons,delay)
}
const observeIcons=new IntersectionObserver(entries=>{
    for(const e of entries){
        if(e.isIntersecting)visibleBadges.add(e.target)
        else visibleBadges.delete(e.target)
    }
    scheduleIcons(80)
})
function watchBadges(){
    observeIcons.disconnect()
    visibleBadges.clear()
    scheduleIcons(100)
    if(prefs.icons)for(const el of $$('[data-badge]'))observeIcons.observe(el)
}
function badge(a){
    const k=a.id.toLowerCase()
    const src=bundledIcons[k]||bundledIcons[familyIcons[k]]||(a.key==='office'?bundledIcons['microsoft.office']:null)||(a.key?`icons/${a.key}.png`:null)
    if(src)return `<img class="app-icon ${iconBackdrops[src]||''}" alt="" src="${esc(src)}">`
    if(prefs.icons&&iconCache.has(k))return `<img class="app-icon" referrerpolicy="no-referrer" alt="" src="${esc(iconCache.get(k).src)}">`
    return `<span class="app-icon fallback" data-badge="${esc(a.id)}">${esc(a.name.slice(0,1).toUpperCase())}</span>`
}

let installed=new Map(),checking=false,checkAgain=false,lastCheck=0,scanNote=''
function installedVersion(id){
    const v=installed.get(id.toLowerCase())
    return v===undefined?'':('Установлено'+(v?' · '+v:''))
}
function scanStatus(){
    const el=$('#scanStatus')
    if(!el)return
    el.textContent=checking?'Проверяем установленные программы…':scanNote||'Проверка ещё не выполнялась'
    $('#rescan').disabled=checking
}
function setInstalled(records){
    installed=new Map(Object.entries(records).map(([id,v])=>[id.toLowerCase(),v]))
    if(filters.installed)return
    for(const row of $$('article[data-id]')){
        const id=row.dataset.id,button=row.querySelector('.install')
        if(button&&!button.classList.contains('queued')&&button.title!==installedVersion(id))
            button.outerHTML=installButton(id)
    }
}
async function scanInstalled(force=false){
    if(checking){if(force)checkAgain=true;return}
    checking=true;scanStatus()
    try{
        const local=await call('registered')
        if(!lastCheck){
            setInstalled(local)
            if(filters.installed)render()
        }
        const records=await call('installed').catch(()=>null)
        setInstalled({...local,...records})
        scanNote=(records?'Совпадений в каталоге — ':'WinGet недоступен. Найдено через реестр — ')+fmt(installed.size)
    }catch{scanNote='Не удалось проверить программы. Повторите проверку.'}
    finally{
        checking=false;lastCheck=Date.now();scanStatus()
        if(filters.installed)render()
        if(checkAgain){checkAgain=false;scanInstalled()}
    }
}
function installButton(id){
    const queued=jobs.some(j=>j.p.id===id&&!j.doneJob)
    const label=queued?'':installedVersion(id)
    return `<button class="install${queued?' queued':label?' installed':''}" title="${esc(label)}">${icon(queued?'download':label?'circle-check':'arrow-down-to-line',16)}${queued?'В очереди':label?'Установлено':'Установить'}</button>`
}
function card(a){
    const caption=a.id===OFFICE?'Microsoft 365 · Word, Excel, PowerPoint':a.key&&!isUrl(a.id)?a.cat:a.id
    return `<article data-id="${esc(a.id)}" title="${esc(a.name+' • '+a.id)}">
        <div class="row">${badge(a)}<div><h3>${esc(a.name)}</h3><div class="meta">${esc(caption)}</div></div>${star(a.id)}</div>
        <footer><span class="meta" title="${a.id===OFFICE?'Варианты установки':a.bytes?'Ориентировочный размер загрузки для x64':'Версия в каталоге'}">${a.id===OFFICE?'Офисный пакет':a.bytes?'≈ '+size(a.bytes):esc(a.version||a.cat)}</span>
        ${installButton(a.id)}</footer></article>`
}
function nav(){
    $('nav').innerHTML=navigation.map(([k,label],i)=>{
        const count=i===1?prefs.favorites.length:i===2?jobs.filter(j=>!j.doneJob).length:0
        return `${i===4?'<small>Категории</small>':''}<button data-page="${label}" class="${page===label?'active':''}">${icon(k)}${label}${count?`<span>${count}</span>`:''}</button>`
    }).join('')
    $('#settings').classList.toggle('active',page==='Настройки')
}
function go(next){
    if(next==='По ссылке')return linkPrompt()
    page=next;search.value='';filters={};limit=48
    $('section').scrollTop=0;render()
}
// Package-specific names complement the WinGet monikers and tags. They never
// participate in installer selection or installed-product recognition.
const aliases={
    'nvidia.nvidiaapp':['nvidia','geforce','geforce experience','nvidia geforce','nvidia experience','nvidia drivers','nvapp','nv app','nvidia control panel','нвидиа','нвидия','нвидиа апп','нвидиа ап','нвидия апп','драйверы nvidia','джифорс экспириенс','гефорс','джефорс'],
    'nvidia.broadcast':['nvidia broadcast','нвидиа бродкаст'],
    'nvidia.geforcenow':['geforce now','gfn','джифорс нау','облачный гейминг'],
    'amd.adrenalin':['amd','amd software','amd adrenaline','radeon','radeon software','amd drivers','драйверы amd','амд адреналин'],
    'intel.inteldriverandsupportassistant':['intel dsa','intel driver assistant','intel drivers','драйверы intel','интел драйверы'],
    'logitech.ghub':['ghub','g hub','logi g hub','лоджитек','лоджитек г хаб','логитек g hub'],
    'logitech.optionsplus':['logitech options+','logi options plus','лоджитек опции'],
    'razerinc.razerinstaller.synapse4':['razer synapse','synapse','рейзер синапс','разер синапс'],
    'asus.armourycrate':['asus armor crate','асус армори крейт'],
    'steelseries.gg':['steelseries','steelseries gg','стилсериес'],
    'corsair.icue.5':['icue','corsair icue','корсар'],
    'guru3d.afterburner':['afterburner','msi afterburner','мси афтербернер'],
    'msi.msicenter':['msi center','мси центр'],
    'techpowerup.gpu-z':['gpuz','gpu z','гпу з'],
    'wagnardsoft.displaydriveruninstaller':['ddu','удаление драйверов видеокарты'],
    'elgato.streamdeck':['stream deck','стримдек']
}
const compactName=s=>s.toLowerCase().replace(/[\s._®™-]+/g,'')
const aliasIds=new Map(Object.entries(aliases).flatMap(([k,names])=>names.map(name=>[compactName(name),k])))
function searchFields(a){
    if(a.fields)return a.fields
    const id=a.id.toLowerCase(),name=a.name.toLowerCase()
    const [moniker,tags]=searchIndex[id]||['','']
    const full=[a.name,a.id,a.tags,a.cat,moniker,...(aliases[id]||[])].join(' ')
    const folded=full.toLowerCase()
    return a.fields={id,name,full,folded,moniker:compactName(moniker),tags:tags+' ',lowerTags:tags.toLowerCase()+' ',
        compact:[compactName(name),compactName(id),compactName(moniker)].join(' ')}
}
function queryFor(q){
    const term=q.toLowerCase(),compact=compactName(q)
    const words=(filters.exact?q:term).split(/\s+/)
    const suite=/^(?:microsoftoffice|msoffice|office|офис|microsoft365|m365|o365|word|excel|powerpoint|ворд|эксель|пакет(?:программ)?(?:office|офис))(?:365|2021|2024)?$/.test(compact)
    return {term,compact,words,preferred:suite?'microsoft.office':aliasIds.get(compact)}
}
function relevance(a,q){
    const s=searchFields(a)
    if(s.id===q.term)return -3
    if(s.id===q.preferred)return -2
    if(s.name===q.term||a.key===q.term||s.moniker===q.compact&&q.compact)return -1
    if(s.name.startsWith(q.term)||a.key?.startsWith(q.term))return 0
    if(s.id.startsWith(q.term+'.')||q.words.every(w=>s.name.includes(w)||s.id.includes(w)))return 1
    return 2
}
function matches(a,q){
    if(filters.kind==='open'&&(!a.key||!a.open))return false
    if(filters.kind==='curated'&&!sys.verified.includes(a.id)||filters.kind==='extra'&&sys.verified.includes(a.id))return false
    if(filters.cat&&!inCategory(a,filters.cat))return false
    if(filters.publisher&&!a.id.split('.')[0].toLowerCase().includes(filters.publisher))return false
    if(filters.version&&!a.version?.toLowerCase().includes(filters.version))return false
    if(filters.size&&(!a.bytes||a.bytes>Number(filters.size)*1e6))return false
    if(filters.installed&&!installed.has(a.id.toLowerCase()))return false
    if(filters.fav&&!fav(a.id))return false
    if(!q)return true
    const s=searchFields(a)
    if(filters.exact)return q.words.every(w=>s.full.includes(w)||s.tags.includes(' '+w+' '))
    if(s.id===q.preferred||q.compact.length>=3&&s.compact.includes(q.compact))return true
    return q.words.every(w=>s.folded.includes(w)||s.lowerTags.includes(' '+w+' '))
}
function render(){
    nav()
    const q=search.value.trim(),filtering=Object.values(filters).some(Boolean)
    const special=['Настройки','Загрузки'].includes(page), favorites=page==='Избранное'
    $('.hero').hidden=page!=='Каталог'||!!q||filtering
    $('#actions').innerHTML=''
    $('#filters').classList.toggle('filtered',filtering)
    $('.sort').hidden=$('.modes').hidden=special
    $('h2').textContent=page
    if(page==='Загрузки')return downloads()
    if(page==='Настройки'){settings();watchBadges();return}
    $('.modes').innerHTML=`<button title="Плитка" class="${!prefs.list?'active':''}">${icon('layout-grid',16)}</button><button title="Список" class="${prefs.list?'active':''}">${icon('list',18)}</button>`
    if(favorites){
        $('#actions').innerHTML=btn('import','Импорт','file-up')+btn('export','Экспорт','file-down')+btn('restore','Выбрать для установки','download','primary')
        $('#export').disabled=$('#restore').disabled=!prefs.favorites.length
        $('#export').onclick=async()=>{if(await call('export',{prefs}))toast('Копия избранного сохранена')}
        $('#import').onclick=importList
        $('#restore').onclick=()=>pick(prefs.favorites.filter(x=>!isUrl(x)).map(info),true)
    }
    if(filtering){
        $('#actions').insertAdjacentHTML('beforeend',btn('reset','Сбросить фильтры','x'))
        $('#reset').onclick=()=>{filters={};render()}
    }
    if(/^https?:\/\//i.test(q)){
        $('h2').textContent='Установка по ссылке'
        content.innerHTML=empty('globe','Проверьте адрес и нажмите Enter, чтобы найти установщики.',btn('resolveUrl','Найти файлы','search','primary'))
        $('#resolveUrl').onclick=()=>discover(q);watchBadges();return
    }
    if(q&&!favorites){
        $('#actions').insertAdjacentHTML('beforeend',btn('gitFind','Найти на GitHub','search')+btn('byUrl','По ссылке','globe'))
        $('#gitFind').onclick=()=>gitFind(q)
        $('#byUrl').onclick=()=>linkPrompt()
    }
    let source=favorites?prefs.favorites.map(info).sort(popularSort):apps
    const query=q?queryFor(q):null
    let list=source.filter(a=>(favorites||page==='Каталог'||inCategory(a,page))&&matches(a,query))
    const sort=$('#sort').value
    if(sort==='az')list.sort((a,b)=>a.name.localeCompare(b.name,'ru'))
    else if(sort)list.sort((a,b)=>!a.bytes?(!b.bytes?0:1):!b.bytes?-1:(a.bytes-b.bytes)*(sort==='big'?-1:1))
    else if(q){
        const ranks=new Map(list.map(a=>[a,relevance(a,query)]))
        list.sort((a,b)=>ranks.get(a)-ranks.get(b))
    }
    $('h2').innerHTML=(page==='Каталог'?(q?'Результаты поиска':'Все приложения'):esc(page))+`<small>${fmt(list.length)}</small>`
    let note=favorites?'<div class="notice">Перед переустановкой Windows экспортируйте избранное на другой диск или флешку. Импорт объединит списки. Ссылки открываются по одной для проверки источника.</div>':''
    if(indexStatus&&page==='Каталог')note+=`<div class="dim">${esc(indexStatus)}</div>`
    if(!list.length&&filters.installed&&checking){content.innerHTML=wait('Проверяем установленные программы…');watchBadges();return}
    if(!list.length){
        content.innerHTML=note+empty(favorites?'star':'search',favorites&&!source.length?'Добавляйте программы звёздочкой в каталоге.':'Ничего не найдено. Измените запрос или фильтры.',btn('alternative',favorites?'К каталогу':'Установить по ссылке'))
        $('#alternative').onclick=()=>go(favorites?'Каталог':'По ссылке');watchBadges();return
    }
    content.innerHTML=note+`<div class="grid ${prefs.list?'compact':''}">${list.slice(0,limit).map(card).join('')}</div>`+(list.length>limit?btn('more','Показать ещё','chevron-down','control more'):'')
    watchBadges()
    if($('#more'))$('#more').onclick=()=>{limit+=48;render()}
}
async function importList(){
    const list=await call('import')
    if(!list)return
    const merged=[...new Set([...prefs.favorites,...list.map(x=>info(x).id)])]
    if(merged.length>500)return toast('Общий список превышает 500 записей')
    const count=merged.length-prefs.favorites.length
    prefs.favorites=merged;await save();render();toast('Добавлено в избранное — '+count)
}
function filterDialog(){
    modal('Фильтры',select('category','Категория',[['','Все категории'],...categories.map(([,x])=>[x,x]),['WinGet','WinGet без категории']],filters.cat)+
        select('kind','Тип программы',[['','Все программы'],['curated','С проверенным адресом издателя'],['open','С открытым кодом в подборке LFA'],['extra','За пределами подборки LFA']],filters.kind)+
        select('fileSize','Размер загрузки',[['','Любой размер'],['10','До 10 МБ'],['50','До 50 МБ'],['100','До 100 МБ'],['250','До 250 МБ']],filters.size)+
        '<label class="field">Издатель в ID пакета<input id="publisher" placeholder="Например, Microsoft" value="'+esc(filters.publisher)+'"></label>'+
        '<label class="field">Номер версии содержит<input id="release" placeholder="Например, 5.3" value="'+esc(filters.version)+'"></label>'+
        '<p>Категории дополнены тегами WinGet. Данные о лицензии и размере доступны в подборке LFA. Неизвестные значения исключаются при фильтрации.</p>'+
        tick('onPC','Только установленные на этом ПК',filters.installed)+tick('onlyFav','Только избранные',filters.fav)+tick('exact','Учитывать регистр при поиске',filters.exact)+
        `<div class="buttons">${btn('resetFilter','Сбросить')}${btn('apply','Применить','','primary')}</div>`)
    const apply=f=>{
        if(page!=='Избранное')page='Каталог'
        filters=f;dlg.close();limit=48;render();$('section').scrollTop=0
    }
    $('#resetFilter').onclick=()=>apply({})
    $('#apply').onclick=()=>apply({publisher:$('#publisher').value.trim().toLowerCase(),version:$('#release').value.trim().toLowerCase(),cat:$('#category').value,kind:$('#kind').value,size:$('#fileSize').value,installed:$('#onPC').checked,fav:$('#onlyFav').checked,exact:$('#exact').checked})
}
function settings(){
    content.innerHTML=`<div class="flat"><h4>Оформление</h4>${select('mode','Тема',[['system','Как в Windows'],['light','Светлая'],['dark','Тёмная']],prefs.theme)}</div>
    <div class="flat"><h4>Значки</h4>${tick('neticons','Загружать значки расширенного каталога',prefs.icons)}
    <p>Основные значки встроены в LFA. Для остальных приложений загружаются изображения из каталогов и значки сайтов через DuckDuckGo.</p></div>

    <div class="flat"><h4>Установленные программы</h4><p id="scanStatus"></p>
    <p>Проверка выполняется на этом ПК через WinGet и реестр Windows. Программы без записи об установке могут не определиться.</p>
    ${btn('rescan','Проверить ещё раз','refresh-cw')}</div>
    <div class="flat"><h4>Каталог приложений</h4><p>${esc(indexStatus||fmt(apps.length)+' приложений в каталоге')} · ${sys.verified.length} с индивидуальными правилами проверки источника.</p>
    <p>Сортировка учитывает популярные приложения для Windows и число загрузок сопоставленных пакетов Chocolatey. Установщики берутся с разрешённых адресов издателей и сверяются по SHA-256. Для GitHub нужно отдельное подтверждение.</p>
    ${btn('refresh','Перечитать каталог','refresh-cw')}</div>
    <div class="flat"><h4>LauncherForAll · LFA 1.0.0</h4>
    <p>${esc(sys.os)} · ${esc(sys.arch)} · сборка ${sys.build}</p><p>Настройки и избранное хранятся в %LocalAppData%\\LauncherForAll\\LauncherForAll.json. История загрузок доступна до закрытия окна. Резервную копию можно создать в разделе «Избранное».</p>
    <p>Размеры на карточках указаны приблизительно для x64. Размер загрузки и место на диске после установки могут отличаться.</p></div>`
    $('#neticons').onchange=e=>{prefs.icons=e.target.checked;watchBadges();save()}
    $('#mode').onchange=e=>{prefs.theme=e.target.value;theme();save()}
    $('#rescan').onclick=()=>scanInstalled(true)
    scanStatus()
    $('#refresh').onclick=loadIndex
}


function appRow(a){
    return `<div class="row">${badge(a)}<div><h3 title="${esc(a.name)}">${esc(a.name)}</h3><div class="meta" title="${esc(a.id)}">${esc(a.id)}</div></div>${star(a.id)}</div>`
}
function dialogStar(a){
    $('dialog .star').onclick=()=>{
        toggle(a.id);$('dialog .star').outerHTML=star(a.id);dialogStar(a)
    }
}

const OFFICE='Microsoft.Office'
function officeCard(a){
    const status=installedVersion(a.id)
    const d=modal('Установка Office',appRow(a)+
        (status?`<p class="detected">${esc(status)}</p>`:'')+`
        <p>В пакет входят Word, Excel, PowerPoint и другие приложения. Выберите вариант по своей лицензии.</p>
        <div class="notice office-option"><h4>Office по моей лицензии</h4>
        <p>Для домашней подписки Microsoft 365, Office 2024, Office 2021 и других выпусков. Войдите на сайте Microsoft и выберите «Установить приложения».</p>
        ${btn('officePortal','Открыть сайт Microsoft','globe')}</div>
        <div class="notice office-option"><h4>Microsoft 365 для предприятий</h4>
        <p>Для корпоративной лицензии. Установщик Microsoft подберёт язык по настройкам Windows и скачает приложения через интернет.</p>
        <div id="review"></div></div>`)
    dialogStar(a)
    $('#officePortal').onclick=()=>call('officePortal')
    const choose=()=>{
        $('#review').innerHTML=btn('officeSetup','Проверить установщик','download','primary')
        $('#officeSetup').onclick=async()=>{
            $('#review').innerHTML=wait('Проверяем загрузчик Microsoft…')
            try{
                const p=await call('resolve',{id:a.id})
                if(current(d)){
                    showReview(p,a)
                    $('#review').scrollIntoView({block:'nearest'})
                }
            }catch(e){
                if(!current(d))return
                choose()
                $('#review').insertAdjacentHTML('afterbegin',`<p class="error">${esc(e.message)}</p>`)
            }
        }
    }
    choose()
}
function review(p){
    let u=new URL(p.url)
    const details=`<div class="sheet"><div>${p.id===OFFICE?'Версия загрузчика':'Версия'}<b>${esc(p.version)}</b></div>
        <div>${p.id===OFFICE?'Только загрузчик':'Размер загрузки'}<b id="measure">${p.bytes?size(p.bytes):'Сервер не сообщил'}</b></div>
        <div>Установщик<b>${p.id===OFFICE?'Microsoft · ODT':esc(p.format.toUpperCase())+' · '+esc(sys.arch)} ${p.id===OFFICE?'':p.manual?'(ваш ПК)':'(автоподбор для ПК)'}</b></div>
        <div>Источник<b>${esc(u.hostname)}</b></div>
        <details ${p.external?'open':''}><summary>Ссылка и SHA-256</summary><code>${esc(p.url)}</code><code>${esc(p.hash||'Контрольная сумма не опубликована')}</code></details></div>`
    return details+`<p>${p.viaWinget?'Установку и проверку выполнит WinGet. Ход установки может отображаться в отдельном окне.':p.hash?'Перед запуском LFA сверит SHA-256 загруженного файла.':'Перед запуском LFA покажет вычисленную SHA-256 для ручной проверки.'}</p>`+
        (p.external?tick('trust','Я проверил репозиторий GitHub и принимаю риск установки'):'')+
        `<div class="buttons">${btn('dismiss','Отмена')}${btn('install',p.id===OFFICE?'Установить Microsoft 365':p.manual?'Скачать и установить':'Установить','download','primary')}</div>`
}
function showReview(p,a){
    $('#review').innerHTML=review(p)
    $('#dismiss').onclick=()=>dlg.close()
    if(p.external){
        $('#install').disabled=true
        $('#trust').onchange=e=>$('#install').disabled=!e.target.checked
    }
    $('#install').onclick=()=>enqueue([{a,p,acceptGitHub:!!$('#trust')?.checked}])
}
async function details(a){
    if(isUrl(a.id))return linkPrompt(a.id)
    if(jobs.some(j=>j.p.id===a.id&&!j.doneJob))return go('Загрузки')
    if(a.id===OFFICE)return officeCard(a)
    const qbt=a.id==='qBittorrent.qBittorrent'
    const d=modal('Установка',appRow(a)+(installedVersion(a.id)?'<p class="detected">'+esc(installedVersion(a.id))+'</p>':'')+(a.standalone?`<p class="notice">Проверенный выпуск ${esc(a.version)} · ${esc(sys.arch)}. ${a.id==='AMD.Adrenalin'?'Загрузчик AMD определит оборудование и предложит драйверы. Указан размер загрузчика.':'Перед установкой убедитесь, что видеокарта поддерживается.'}</p>`:select('version','Версия',[['','Автоматически · последняя совместимая']]))+
        (qbt?select('build','Сборка',[['','Стандартная · рекомендуется'],['lt12','Альтернативная · libtorrent 1.2']]):'')+
        '<div id="review"></div>')
    dialogStar(a)
    let counter=0
    async function update(){
        const n=++counter
        const version=$('#version')?.value||''
        if(qbt){
            $('#build').disabled=!!version
            if(version)$('#build').value=''
        }
        $('#review').innerHTML=wait('Подбор установщика и проверка размера…')
        try{
            const p=await call('resolve',{id:a.id,version,lt12:qbt&&$('#build').value==='lt12'})
            if(!current(d)||n!==counter)return
            showReview(p,a)
        }catch(e){
            if(!current(d)||n!==counter)return
            $('#review').innerHTML=`<p class="error">${esc(e.message)}</p><div class="buttons">${btn('manual','По ссылке')}${btn('retry','Повторить','refresh-cw')}</div>`
            $('#retry').onclick=update;$('#manual').onclick=()=>linkPrompt()
        }
    }
    if(a.standalone){update();return}
    $('#version').onchange=update
    if(qbt)$('#build').onchange=update
    call('versions',{id:a.id}).then(versions=>{
        if(!current(d))return
        for(const v of versions)$('#version').add(new Option(v,v))
    }).catch(()=>{if(current(d))$('#version').title='Список предыдущих версий недоступен'})
    update()
}
async function gitFind(q){
    const d=modal('Поиск на GitHub',wait('Ищем репозитории по названию…'))
    try{
        const repos=await call('github',{q})
        if(!current(d))return
        if(!repos.length)throw new Error('Репозитории не найдены. Уточните название или вставьте ссылку.')
        modal('Репозитории GitHub','<p>Проверьте владельца проекта. Результаты поиска могут включать неофициальные сборки. Выберите репозиторий для просмотра релизов.</p><div class="picklist">'+repos.map((repo,i)=>
            '<button class="repo" data-repo="'+i+'"><b>'+esc(repo.name)+'</b><small>★ '+fmt(repo.stars)+'</small>'+icon('chevron-right',17)+'</button>').join('')+'</div>')
        $$('.repo').forEach(el=>el.onclick=()=>discover('https://github.com/'+repos[Number(el.dataset.repo)].name))
    }catch(e){if(current(d))modal('Поиск на GitHub','<p class="error">'+esc(e.message)+'</p>')}
}
function linkPrompt(value=''){
    modal('Установка по ссылке',`<p>Вставьте HTTPS-ссылку на репозиторий GitHub, страницу загрузок издателя или непосредственно на EXE или MSI.</p>
    <form><label class="field">Адрес<input id="address" type="url" required maxlength="2048" placeholder="https://github.com/ip7z/7zip" value="${esc(value)}"></label><p>LFA подберёт оригинальный установщик по известному сайту издателя. Ссылки с неподтверждённых сайтов блокируются. На GitHub проверяйте владельца проекта самостоятельно.</p>
    <div class="buttons">${btn('findFiles','Найти файлы','search','primary')}</div></form>`)
    $('dialog form').onsubmit=e=>{e.preventDefault();discover($('#address').value.trim())}
    $('#address').focus()
}
async function discover(url){
    const d=modal('Поиск установщиков',wait('Проверяем ссылки и доступные релизы…'))
    try{
        const list=await call('links',{q:url})
        if(!current(d))return
        if(!list[0].manual){
            const app=info(list[0].id)
            if(app.id===OFFICE)return officeCard(app)
            modal('Установщик из каталога',appRow(app)+'<p>Для указанного адреса найден пакет издателя. Проверьте название и версию перед установкой.</p><div id="review"></div>')
            dialogStar(app);showReview(list[0],app);return
        }
        const a=info(url)
        const rank=p=>{
            const s=fileName(p.url).toLowerCase()
            if(/arm64|aarch64/.test(s))return sys.arch==='ARM64'?0:4
        if(/x64|x86_64|amd64|win64|64bit/.test(s))return sys.arch==='x64'?0:2
            if(/x86|win32|ia32|32bit|-arm\b/.test(s))return 3
            return 1
        }
        const order=[...new Set(list.map(p=>p.version))]
        list.sort((a,b)=>order.indexOf(a.version)-order.indexOf(b.version)||rank(a)-rank(b))
        const num=modal('Выберите файл',appRow(a)+select('asset',`Найдено файлов — ${list.length}`,list.map((p,i)=>[String(i),`${p.version} · ${fileName(p.url)} ${p.bytes?'· '+size(p.bytes):''}`]))+
            '<p>Порядок зависит от метки архитектуры в имени. Проверьте совместимость и назначение файла.</p><div id="review"></div>')
        dialogStar(a)
        function change(){
            const p=list[Number($('#asset').value)]
            showReview(p,a)
            if(!p.bytes)call('size',{token:p.token}).then(bytes=>{
                p.bytes=bytes
                if(bytes&&current(num)&&list[Number($('#asset').value)]===p)$('#measure').textContent=size(bytes)
            }).catch(()=>{})
        }
        $('#asset').onchange=change;change()
    }catch(e){
        if(!current(d))return
        modal('Не удалось получить файлы',`<p class="error">${esc(e.message)}</p>`+btn('back','Изменить ссылку','arrow-left'))
        $('#back').onclick=()=>linkPrompt(url)
    }
}
function pick(list,restore=false){
    modal(restore?'Восстановление избранного':'Быстрый старт',
        `<p>${restore?'Проверьте выбранные программы. Записи по прямым ссылкам открываются отдельно в избранном.':'Выберите нужные программы. На следующем шаге можно проверить версии и размер загрузки.'}</p>
        <div class="picklist">${list.map((a,i)=>`<label class="tick pick"><input type="checkbox" value="${i}" ${a.id!==OFFICE&&!installedVersion(a.id)&&(restore||[0,1,2,4].includes(i))?'checked':''}>${badge(a)}<b>${esc(a.name)}${a.id===OFFICE?' · Microsoft 365 для предприятий':''}</b><span class="dim">${installedVersion(a.id)?'Установлено':a.bytes?'≈ '+size(a.bytes):'WinGet'}</span></label>`).join('')}</div>
        <div class="buttons">${btn('pickCancel','Закрыть')}${btn('checkApps','Проверить','arrow-right','primary')}</div>`)
    $('#pickCancel').onclick=()=>dlg.close()
    $('#checkApps').disabled=!$('.pick input:checked')
    $('#checkApps').onclick=()=>{const selected=$$('.pick input:checked').map(e=>list[Number(e.value)]);if(selected.length)batch(selected)}
    $('.picklist').onchange=()=>$('#checkApps').disabled=!$('.pick input:checked')
}
async function batch(list){
    const d=modal('Проверка программ',wait('Подбираем совместимые версии…')+'<progress></progress><p id="count"></p>')
    let index=0,done=0
    const entries=list.map(a=>({a}))
    async function worker(){
        while(current(d)&&index<entries.length){
            const entry=entries[index++]
            try{
                if(jobs.some(j=>j.p.id===entry.a.id&&!j.doneJob))throw new Error('В очереди')
                entry.p=await call('resolve',{id:entry.a.id})
            }catch(e){entry.error=e.message}
            if(!current(d))return
            $('dialog progress').value=++done/entries.length
            $('#count').textContent=`Проверено ${done} из ${entries.length}`
        }
    }
    await Promise.all([worker(),worker(),worker()])
    if(!current(d))return
    const good=entries.filter(e=>e.p),total=good.reduce((s,e)=>s+e.p.bytes,0)
    const trust=good.some(e=>e.p.external)
    modal('Очередь установки',`<p>Доступно ${good.length} из ${list.length} · ${good.every(e=>e.p.bytes)?'':'известный объём '}${size(total)}. Установщики откроются по очереди.</p>
        <div class="picklist">${entries.map(({a,p,error})=>`<div class="notice"><b>${esc(a.name)}${a.id===OFFICE?' · Microsoft 365 для предприятий (размер загрузчика)':''}</b> ${p?`${esc(p.version)} · ${size(p.bytes)}<details ${p.external?'open':''}><summary>${esc(new URL(p.url).hostname)}</summary>${esc(p.url)}</details>`:`<div class="error">${esc(error)}</div>`}</div>`).join('')}</div>
        ${trust?tick('trust','Я проверил репозитории GitHub и принимаю риск установки'):''}
        <div class="buttons">${btn('back','Назад')}${btn('startBatch','Установить ('+good.length+')','download','primary')}</div>`)
    $('#back').onclick=()=>pick(list,true)
    $('#startBatch').disabled=!good.length||trust
    if(trust)$('#trust').onchange=e=>$('#startBatch').disabled=!e.target.checked
    $('#startBatch').onclick=()=>enqueue(good.map(e=>({...e,acceptGitHub:!!$('#trust')?.checked})))
}
function enqueue(entries){
    dlg.close()
    for(const entry of entries){
        if(!jobs.some(j=>j.p.id===entry.p.id&&!j.doneJob))jobs.push({...entry,stage:'waiting',done:0,total:entry.p.bytes})
    }
    go('Загрузки');pump()
}
async function pump(){
    if(queueBusy)return
    queueBusy=true
    for(const j of jobs){
        if(j.doneJob)continue
        j.stage='start'
        try{j.message=await call('start',{token:j.p.token,acceptGitHub:!!j.acceptGitHub})}
        catch(e){j.error=e.message}
        j.doneJob=true;render()
        if(!j.error)scanInstalled(true)
    }
    queueBusy=false
}
function downloads(){
    if(!jobs.length){content.innerHTML=empty('download','В этом сеансе ещё не было загрузок.',btn('toCatalog','Перейти в каталог'));$('#toCatalog').onclick=()=>go('Каталог');watchBadges();return}
    const stages={waiting:'В очереди',start:'Подготовка…',download:'Загрузка',setup:'Открыт установщик Windows',winget:'Установка через WinGet'}
    content.innerHTML=jobs.map((j,i)=>{
        const percent=j.total?Math.round(j.done/j.total*100):0
        return `<div class="item"><div class="row">${badge(j.a)}<div><h3>${esc(j.a.name)}</h3><div class="meta">${esc(j.p.version)} · ${esc(new URL(j.p.url).hostname)} · ${size(j.total)}</div></div>
        ${!j.doneJob&&['waiting','download'].includes(j.stage)?btn('stop'+i,'Отменить','x'):''}</div>
        <div class="${j.error?'error':'dim'}">${esc(j.message||j.error||stages[j.stage])} ${!j.doneJob&&j.stage==='download'&&j.done?` · ${size(j.done)} ${j.total?'· '+percent+'%':''}`:''}</div>
        ${j.doneJob||j.stage==='waiting'?'':`<progress ${j.total&&j.stage==='download'?`value="${j.done}" max="${j.total}"`:''}></progress>`}</div>`
    }).join('')
    watchBadges()
    jobs.forEach((j,i)=>{
        const stop=$('#stop'+i)
        if(stop)stop.onclick=()=>{
            if(j.stage==='waiting'){j.doneJob=true;j.message='Отменено';render()}
            else call('cancel',{token:j.p.token})
        }
    })
}
async function loadIndex(){
    indexStatus='Читаем каталог WinGet…';render()
    try{
        const records=await call('index')
        const expanded=[]
        byId.clear()
        for(const a of sys.apps)byId.set(a.id.toLowerCase(),a)
        for(const [id,name,version] of records){
            const k=id.toLowerCase()
            if(byId.has(k)){const app=byId.get(k);if(!app.standalone)app.version=version;continue}
            const tags={'yandex.browser':'яндекс браузер yandex browser','yandex.disk':'яндекс диск yandex disk','yandex.music':'яндекс музыка yandex music','yandex.messenger':'яндекс мессенджер yandex messenger','oracle.javaruntimeenvironment':'java jre ява джава'}[k]
            const label=k.startsWith('oracle.jdk.')?'Java JDK '+id.slice(11).replace('.',' · '):name
            const a={id,name:label,version,tags,cat:'WinGet'}
            byId.set(k,a);expanded.push(a)
        }
        
        apps=[...sys.apps,...expanded].sort(popularSort)
        indexStatus=''
    }catch(e){indexStatus=e.message+' Доступны подборка LFA и поиск по ссылке.'}
    render()
}
async function init(){
    sys=await call('init');prefs=sys.prefs
    for(const a of sys.apps)if(a.standalone)bundledIcons[a.id.toLowerCase()]='icons/'+a.key+'.png'
    showWindowState(sys.maximized)
    if(!sys.nativeDrag){
        for(const area of $$('header,.brand')){
            area.onmousedown=e=>{
                if(e.button===0&&!e.target.closest('button,.search'))
                    windowCommand(e.detail===2?'maximize':'drag')
            }
        }
    }
    apps=sys.apps.slice().sort(popularSort);apps.forEach(a=>byId.set(a.id.toLowerCase(),a))
    $('.search').insertAdjacentHTML('afterbegin',icon('search'))
    $('#filters').innerHTML=icon('sliders-horizontal',17)+'Фильтры'
    $('#settings').innerHTML=icon('settings')+'Настройки'
    $('.pc').innerHTML=icon('monitor',22)+`<div><strong>${esc(sys.os)}</strong><small>64-разрядная · ${esc(sys.arch)}</small></div>`
    $('#starter').innerHTML+=icon('arrow-right',16)
    $('#starter').onclick=()=>pick(sys.apps.slice(0,12))
    $('.sort').insertAdjacentHTML('beforeend',icon('chevron-down',16))
    $('#sort').onchange=()=>{limit=48;render()}
    $('.modes').onclick=e=>{if(e.target.closest('button')){prefs.list=e.target.closest('button')===$('.modes button:last-child');save();render()}}
    $('#settings').onclick=()=>go('Настройки')
    $('nav').onclick=e=>{let b=e.target.closest('button');if(b)go(b.dataset.page)}
    $('#filters').onclick=filterDialog
    $('#theme').onclick=()=>{prefs.theme=document.documentElement.classList.contains('dark')?'light':'dark';theme();save();if(page==='Настройки')settings()}
    matchMedia('(prefers-color-scheme: dark)').onchange=theme
    theme()
    content.addEventListener('click',e=>{
        const el=e.target.closest('article')
        if(!el)return
        const a=info(el.dataset.id)
        if(e.target.closest('.star'))toggle(a.id)
        else details(a)
    })
    search.oninput=()=>{
        if(!['Избранное','Каталог'].includes(page))page='Каталог'
        limit=48;$('section').scrollTop=0;render()
    }
    search.onkeydown=e=>{
        if(e.key==='Enter'){
            if(isUrl(search.value.trim()))discover(search.value.trim())
            else $('article')?.click()
        }
    }
    document.onkeydown=e=>{
        if(e.ctrlKey&&e.code==='KeyK'&&!dlg.open){e.preventDefault();search.focus();search.select()}
    }
    if(sys.warning)toast(sys.warning)
    window.addEventListener('focus',()=>{if(Date.now()-lastCheck>60000)scanInstalled()})
    scanInstalled()
    await loadIndex()
}
init()


