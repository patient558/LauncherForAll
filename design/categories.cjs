const fs=require('fs'),{execFile}=require('child_process');
const groups={
 'Браузеры':['browser','web-browser'],
 'Общение':['chat','messenger','messaging','conference','email','communication'],
 'Мультимедиа':['audio','video','image','music','photo','graphics','media','player'],
 'Утилиты':['utility','utilities','archive','system','tools','file-manager','download'],
 'Работа':['office','productivity','notes','document','pdf','business'],
 'Разработка':['development','developer','programming','ide','git','code-editor','compiler'],
 'Игры':['game','gaming','games'],
 'Безопасность':['security','antivirus','encryption','password','firewall','vpn']
}
const tasks=Object.entries(groups).flatMap(([group,words])=>words.map(word=>[group,word])),result={}
async function worker(){while(tasks.length){
    const [group,word]=tasks.shift()
    await new Promise(resolve=>execFile(process.env.LOCALAPPDATA+'/Microsoft/WindowsApps/winget.exe',['search','--tag',word,'-s','winget','--disable-interactivity'],{windowsHide:true,maxBuffer:16000000},(err,out)=>{
        const ids=out.split(/\r?\n/).map(x=>x.match(/\s(\S+\.\S+)\s+\S+\s+Tag:/)?.[1]).filter(Boolean)
        if(!result[group])result[group]=new Set()
        ids.forEach(id=>result[group].add(id.toLowerCase()))
        resolve()
    }))
}}
Promise.all([worker(),worker(),worker()]).then(()=>{
 let data=Object.fromEntries(Object.keys(groups).map(k=>[k,[...result[k]].sort()]))
 console.log(Object.keys(data).map(k=>[k,data[k].length]))
 fs.writeFileSync('assets/groups.js','const groupIds='+JSON.stringify(data)+';')
})
