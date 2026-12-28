// Coordinator only. No messages or network calls. Run from the project root.
import { readFileSync, mkdirSync, writeFileSync, appendFileSync } from 'node:fs'
import { createHash } from 'node:crypto'
import { resolve } from 'node:path'
import { pathToFileURL } from 'node:url'

const read = p => readFileSync(p,'utf8').replace(/^\uFEFF/,'')
const team = ['settings','server','protection','client','addons','qa']
const uuid = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i
export function inspect(root, role) {
  if (!team.includes(role)) throw Error('Unknown specialist')
  const roster = JSON.parse(read(resolve(root,'.drn-data/threads.json')))
  const members = [...team,'coordinator'].map(k=>roster[k])
  if (members.some(m=>m?.hostId!=='local'|| !uuid.test(m.threadId)) ||
      new Set(members.map(m=>m.threadId)).size!==members.length) throw Error('Review roster')
  const board = read(resolve(root,'Docs/Team/Board.md'))
  const lines = board.split('## Rolling queue')[1]?.split('\n## ')[0].split('\n') ?? []
  const rows = lines.filter(s=>s.startsWith('- **'+role+'** '))
  if(rows.length!==1) throw Error('Missing or ambiguous role queue')
  const handoff = read(resolve(root,'Docs/Team/'+role+'.md'))
  const digest = createHash('sha256').update(board+'\0'+handoff).digest('hex').slice(0,20)
  return {role,thread:roster[role].threadId,digest,queue:rows[0],checkpoint:handoff.split('\n')[0].trim()}
}

// For unloaded threads the coordinator supplies a second observation from
// wait_threads, checks nonarchived history and rereads the turn before sending.
export function claim(root,[role,id,thread,turn,state,result,digest,waitTurn,waitThread,waitState,waitResult,history]) {
  const row = inspect(root,role)
  if(thread!==row.thread || !uuid.test(turn)) throw Error('Wrong destination or missing turn')
  if(result!=='completed'||!['idle','notLoaded'].includes(state)) throw Error('Review active, interrupted or uncertain turn')
  if(row.digest!==digest) throw Error('Board or handoff changed. Review again')
  if(/\bREVIEW-HOLD\b/i.test(row.queue)) throw Error('REVIEW-HOLD on role queue')
  if(/^(?:CFG-(?:249|250|251)|PROP-(?:135|136|137|868|869)|CORE-(?:212|213|214))$/i.test(id)) throw Error('REVIEW-HOLD on original task')
  if(!/^[A-Z]+-\d+$/.test(id)||!row.queue.split(/\s+/).includes(id)) throw Error('Unassigned ID')
  if(state==='notLoaded'){
    if(waitThread!==thread||waitTurn!==turn||waitState!==state||waitResult!=='completed'||history!=='nonarchived')
      throw Error('Missing or stale independent turn confirmation')
    const line=row.queue.trimEnd()
    const ids=line.match(/\b[A-Z]+-\d+\b/g)??[]
    if(!line.startsWith('- **'+role+'** '+id+' ')||!line.endsWith('. READY')||ids.length!==1||/\bIN PROGRESS\b/.test(line))
      throw Error('Expected exact single READY assignment')
  }
  const folder=resolve(root,'.drn-data/claims')
  mkdirSync(folder,{recursive:true})
  const record={role,id,thread,turn,state,result,digest,at:new Date().toISOString()}
  if(state==='notLoaded') Object.assign(record,{waitThread,waitTurn,waitState,waitResult,history})
  // One dispatch per completed turn, including after coordinator restarts.
  writeFileSync(resolve(folder,thread+'-'+turn+'.json'),JSON.stringify(record),{flag:'wx'})
  return record
}

if(process.argv[1] && import.meta.url===pathToFileURL(resolve(process.argv[1])).href){
  const [command,...args]=process.argv.slice(2)
  try {
    if(command==='inspect') console.log(JSON.stringify(inspect('.',args[0])))
    else if(command==='claim') console.log(JSON.stringify(claim('.',args)))
    else if(command==='tick' && uuid.test(args[0])){
      const record={at:new Date().toISOString(),turn:args[0],source:args[1]==='heartbeat'?'heartbeat':'manual'}
      appendFileSync('.drn-data/coordinator.jsonl',JSON.stringify(record)+'\n')
      console.log(JSON.stringify(record))
    } else throw Error('Use inspect <role>, claim <role> <id> <thread> <turn> <state> <result> <digest> or tick <turn> <source>')
  } catch(e){ console.error(e.message);process.exitCode=1 }
}
