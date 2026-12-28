import '../data-folder.mjs';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const cli = fileURLToPath(new URL('../../Tools/Acceptance.mjs', import.meta.url));
const template = JSON.parse(readFileSync(new URL('../../Docs/QA/Acceptance.template.json', import.meta.url), 'utf8'));
const digest = 'A5'.repeat(32);
// Missing CLI must not look like successful validation of every negative case.
assert.ok(statSync(cli).isFile());

function fixture(t) {
  const dir = mkdtempSync(join(tmpdir(), 'drn acceptance gap-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const row = { ...template.cases.find(c => c.id === 'dedicated-join'),
    mode: 'live', result: 'pass', utc: '2020-01-01T00:00:00Z', actual: 'Synthetic fixture only' };
  for (const key of ['clientA', 'clientB', 'server']) {
    row[key] = key + '.log';
    writeFileSync(join(dir, row[key]), 'synthetic ' + key);
  }
  const report = { build: digest, map: 'qa.harbor', operator: 'fixture', cases: [row] };
  function run(input, exit = 0) {
    const output = join(dir, 'gap.json');
    const args = [cli, digest, output];
    if (input !== undefined) {
      const file = join(dir, 'report.json');
      writeFileSync(file, typeof input === 'string' ? input : JSON.stringify(input));
      args.push(file);
    }
    const child = spawnSync(process.execPath, args, { encoding: 'utf8', cwd: dir });
    assert.ifError(child.error);
    assert.equal(child.status, exit, child.stderr || child.stdout);
    if (exit === 0) return JSON.parse(readFileSync(output, 'utf8'));
  }
  return { dir, report, row, run };
}

const extended = ['forced-respawn', 'private-payments', 'purchase-recovery', 'property-recovery',
  'food-reconnect', 'clean-addons', 'load-64', 'standalone'];
const plan = readFileSync(new URL('../../Docs/Plan.md', import.meta.url), 'utf8');
const areas = new Map([...plan.matchAll(/^\| ([A-Z][^|]+) \| [^|]+ \| ([^|]+) \|/gm)]
  .filter(([, area]) => area !== 'Owner area')
  .map(([, area, scope]) => ['plan-' + area.toLowerCase().replace(/[^a-z0-9]+/g, '-'), scope]));
assert.ok(areas.size >= 13);

function expectGap(actual, report = template) {
  assert.equal(actual.digest, digest);
  assert.equal(actual.manualReviewRequired, true);
  assert.ok(!('complete' in actual));
  const rows = new Map(actual.cases.map(row => [row.id, row]));
  assert.equal(rows.size, actual.cases.length);
  const paired = ['clientA', 'clientB', 'server'];
  const requirements = new Map(template.cases.map(row => [row.id,
    Object.keys(row).filter(key => !['id', 'result', 'mode', 'utc', 'actual'].includes(key))]));
  for (const id of extended) requirements.set(id, [...paired, 'trace']);
  for (const id of areas.keys()) requirements.set(id, paired);
  let accepted = 0;
  for (const [id, files] of requirements) {
    const row = rows.get(id);
    assert.ok(row, id);
    assert.equal(row.mode, id === 'client-artifact' ? 'artifact' : 'live', id);
    assert.deepEqual(new Set(row.files), new Set(files), id);
    assert.ok(row.scope.trim(), id);
    if (areas.has(id)) assert.equal(row.scope, areas.get(id), id);
    const input = report.cases.find(c => c.id === id);
    const reason = !input ? 'missing' : input.result !== 'pass' ? input.result :
      report.build === digest ? 'manual review' : 'stale';
    assert.equal(row.reason, reason, id);
    assert.equal(row.status, reason === 'manual review' ? 'accepted' : 'pending', id);
    if (row.status === 'accepted') accepted++;
  }
  assert.equal(actual.cases.filter(row => row.status === 'accepted').length, accepted);
  assert.equal(actual.accepted, accepted);
  assert.equal(actual.pending, actual.cases.length - accepted);
}

for (const scenario of ['no report', 'blank template', 'pending subset', 'older build', 'current join only']) {
  test('synthetic acceptance gap: ' + scenario, t => {
    const { report, run } = fixture(t);
    if (scenario === 'no report') return expectGap(run());
    if (scenario === 'blank template') return expectGap(run(template));
    if (scenario === 'pending subset') report.cases = template.cases.slice(0, 1);
    if (scenario === 'older build') report.build = 'B6'.repeat(32);
    expectGap(run(report), report);
  });
}

for (const [name, change] of Object.entries({
  'load without trace': ({ row }) => { row.id = 'load-64'; },
  'duplicate case': ({ report, row }) => report.cases.push({ ...row }),
  'simulated pass': ({ row }) => { row.mode = 'simulated'; },
  'future UTC': ({ row }) => { row.utc = '2999-01-01T00:00:00Z'; },
  'missing attachment': ({ row }) => { row.server = 'absent.log'; },
  'empty attachment': ({ dir, row }) => writeFileSync(join(dir, row.clientA), ''),
  'reused attachment': ({ row }) => { row.clientB = row.clientA; },
  'explicit completion': ({ report }) => { report.complete = true; }
})) {
  test('reject synthetic ' + name, t => {
    const f = fixture(t);
    change(f);
    f.run(f.report, 1);
  });
}

test('reject malformed report JSON', t => fixture(t).run('{', 1));