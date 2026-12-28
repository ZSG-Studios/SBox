import test from 'node:test'
import assert from 'node:assert/strict'
import { mkdtempSync,mkdirSync,writeFileSync,rmSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

// Fixtures go under the repository's one data folder, however the test is started.
const scratch=fileURLToPath(new URL('../.data_drn/tmp/dispatch',import.meta.url))
mkdirSync(scratch,{recursive:true})
import { join } from 'node:path'
import { randomUUID } from 'node:crypto'
import { inspect,claim } from './Dispatch.mjs'

test('unloaded completed turn requires independent current evidence',async t=>{
  const root=mkdtempSync(join(scratch,'drn-unloaded-'))
  t.after(()=>rmSync(root,{recursive:true,force:true}))
  for(const dir of ['Docs/Team','.drn-data']) mkdirSync(join(root,dir),{recursive:true})
  const roster=Object.fromEntries('server settings protection qa client addons coordinator'.split(' ').map(k=>[k,{hostId:'local',threadId:randomUUID()}]))
  writeFileSync(join(root,'.drn-data/threads.json'),JSON.stringify(roster))
  writeFileSync(join(root,'Docs/Team/client.md'),'Frozen')
  const thread=roster.client.threadId,turn=randomUUID()
  const setup=(label='UI-3029 Panel evidence. READY')=>{
    writeFileSync(join(root,'Docs/Team/Board.md'),'## Rolling queue\n- **client** '+label+'\n')
    return ['client','UI-3029',thread,turn,'notLoaded','completed',inspect(root,'client').digest,
      turn,thread,'notLoaded','completed','nonarchived']
  }
  const args=setup()
  for(const [name,index,value] of [['roster',2,randomUUID()],['active',4,'active'],['failed',5,'failed'],
    ['digest',6,'stale'],['newer turn',7,randomUUID()],['wrong observer thread',8,randomUUID()],
    ['now active',9,'active'],['interrupted',10,'interrupted'],['archived',11,'archived']])
    await t.test(name,()=>assert.throws(()=>claim(root,args.with(index,value))))
  assert.throws(()=>claim(root,args.slice(0,7)))
  for(const label of ['UI-3029 REVIEW-HOLD. READY','UI-3029 Work. IN PROGRESS','UI-3029 UI-3030. READY','UI-3029 Work. HANDOFF'])
    assert.throws(()=>claim(root,setup(label)))
  const accepted=claim(root,setup())
  assert.equal(accepted.state,'notLoaded')
  assert.equal(accepted.waitTurn,turn)
  assert.throws(()=>claim(root,args),/EEXIST/)
  assert.throws(()=>claim(root,args.with(4,'idle').slice(0,7)),/EEXIST/)
})

test('Coordinator dispatch safety',async t=>{
  const root=mkdtempSync(join(scratch,'drn-test-'))
  t.after(()=>rmSync(root,{recursive:true,force:true}))
  for (const dir of ['Docs/Team','.drn-data']) mkdirSync(join(root,dir),{recursive:true})
  const write=(file,data)=>writeFileSync(join(root,file),data)
  const roster=Object.fromEntries('server settings protection qa client addons coordinator'.split(' ').map(k=>[k,{hostId:'local',threadId:randomUUID()}]))
  write('.drn-data/threads.json',JSON.stringify(roster))
  write('Docs/Team/Board.md','## Rolling queue\n- **qa** QA-11 tests QA-12 docs\n')
  write('Docs/Team/qa.md','Ready')
  const {thread,digest}=inspect(root,'qa')
  const args=['qa','QA-11',thread,randomUUID(),'idle','completed',digest]
  for(const [name,index,value] of [['wrong role',0,'server'],['wrong ID',1,'QA-10'],['wrong thread',2,randomUUID()],['active',4,'active'],['interrupted',5,'interrupted'],['failed',5,'failed']]){
    await t.test(name,()=>assert.throws(()=>claim(root,args.with(index,value))))
  }
  await t.test('REVIEW-HOLD blocks a valid idle claim only on the held queue',()=>{
    const board='## Rolling queue\n- **qa** QA-11 tests QA-12 docs\n'
    write('Docs/Team/client.md','Ready')
    write('Docs/Team/Board.md',board+'- **client** UI-99 REVIEW-HOLD\n')
    const held=inspect(root,'client')
    const turn=randomUUID()
    assert.throws(()=>claim(root,['client','UI-99',held.thread,turn,'idle','completed',held.digest]),/REVIEW-HOLD/)
    const control=inspect(root,'qa')
    assert.equal(claim(root,args.with(3,turn).with(6,control.digest)).id,'QA-11')
    write('Docs/Team/Board.md',board)
  })
  for (const [role,blocked,independent] of [
    ['settings',['CFG-249','CFG-250','CFG-251'],'CFG-252'],
    ['protection',['PROP-135','PROP-136','PROP-137'],'PROP-138'],
    ['server',['CORE-212','CORE-213','CORE-214'],'CORE-215']
  ]) {
    await t.test(role+' original IDs stay held on an unheld row',()=>{
      const board='## Rolling queue\n- **qa** QA-11 tests QA-12 docs\n'
      write('Docs/Team/'+role+'.md','Ready')
      write('Docs/Team/Board.md',board+'- **'+role+'** '+[...blocked,independent].join(' ')+'\n')
      const row=inspect(root,role)
      const turn=randomUUID()
      const attempt=(id,state='idle')=>claim(root,[role,id,row.thread,turn,state,'completed',row.digest])
      for (const id of blocked) assert.throws(()=>attempt(id),/REVIEW-HOLD on original task/,id)
      assert.throws(()=>attempt(independent,'active'),/Review active/)
      assert.equal(attempt(independent).id,independent)
      write('Docs/Team/Board.md',board)
    })
  }
  await t.test('only one send per idle turn',()=>{
    claim(root,args)
    assert.throws(()=>claim(root,args.with(1,'QA-12')),/EEXIST/)
  })
  await t.test('stale handoff and refreshed next turn',()=>{
    const next=args.with(3,randomUUID())
    write('Docs/Team/qa.md','QA-11 complete')
    assert.throws(()=>claim(root,next),/changed/)
    claim(root,next.with(1,'QA-12').with(6,inspect(root,'qa').digest))
  })
  await t.test('duplicate roster',()=>{
    roster.qa=roster.server
    write('.drn-data/threads.json',JSON.stringify(roster))
    assert.throws(()=>inspect(root,'qa'),/roster/)
  })
})
