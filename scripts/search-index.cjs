// Optional refresh: node scripts/search-index.cjs build/Public/index.db
// Only search hints come from this snapshot. Installers and versions are resolved separately.
const fs=require('node:fs')
const path=require('node:path')
const {DatabaseSync}=require('node:sqlite')
const db=new DatabaseSync(process.argv[2],{readOnly:true})
const metadata={}
for(const row of db.prepare('select id,moniker from packages where moniker is not null').iterate()){
    metadata[row.id.toLowerCase()]=[row.moniker,'']
}
for(const {id,tag} of db.prepare('select p.id,t.tag from packages p join tags2_map m on m.package=p.rowid join tags2 t on m.tag=t.rowid').iterate()){
    if(!tag||tag.length>60||/[:/\\]|\.inf$/.test(tag))continue
    const item=metadata[id.toLowerCase()]??=['','']
    item[1]+=' '+tag
}
db.close()
fs.writeFileSync(path.resolve(__dirname,'../assets/search-index.js'),'const searchIndex='+JSON.stringify(metadata)+';\n')
console.log('Indexed packages:',Object.keys(metadata).length)
