import '../data-folder.mjs';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const cli = fileURLToPath(new URL('./evidence.mjs', import.meta.url));
const docs = new URL('../../Docs/QA/', import.meta.url);
const template = JSON.parse(readFileSync(new URL('Acceptance.template.json', docs), 'utf8'));

test('template follows checklist order and includes both signoff records', () => {
  const checklist = readFileSync(new URL('Multiplayer.md', docs), 'utf8');
  const rows = [...checklist.matchAll(/^\| ([a-z][a-z-]*) \|/gm)].map(m => m[1]);
  assert.equal(rows.length, 9);
  assert.deepEqual(template.cases.map(c => c.id), [...rows, 'rpc-recipients', 'client-artifact']);
});

function fixture(t) {
  const folder = mkdtempSync(join(tmpdir(), 'drn qa-'));
  t.after(() => rmSync(folder, { recursive: true, force: true }));
  const report = structuredClone(template);
  Object.assign(report, {build:'fixture', map:'fixture', operator:'fixture'});
  for (const row of report.cases) {
    Object.assign(row, {mode: row.id === 'client-artifact' ? 'artifact' : 'live',
      result:'pass', utc:'2026-12-12T12:00:00Z', actual:'synthetic fixture'});
    for (const key of ['clientA','clientB','server','trace','inspection']) {
      if (!(key in row)) continue;
      row[key] = key + '.log';
      writeFileSync(join(folder, row[key]), 'synthetic ' + key);
    }
  }
  writeFileSync(join(folder, 'empty.log'), '');
  return {report, run(data = JSON.stringify(report)) {
    const file = join(folder, 'report.json');
    writeFileSync(file, data);
    return spawnSync(process.execPath, [cli, file], {encoding:'utf8'});
  }};
}

test('synthetic complete report with relative files and BOM', t => {
  const {report, run} = fixture(t);
  const result = run('\uFEFF' + JSON.stringify(report));
  assert.equal(result.status, 0, result.stderr);
  assert.match(result.stdout, /^COMPLETE — 11\/11/);
});
test('malformed input exits 2', t => assert.equal(fixture(t).run('{').status, 2));

for (const [label, change, expected] of [
  ['blank template', r => Object.assign(r, template), /Missing build[\s\S]*pending/],
  ['simulated', r => r.cases[1].mode = 'simulated', /needs live, received simulated/],
  ['static', r => r.cases[1].mode = 'static', /needs live, received static/],
  ['missing row', r => r.cases.pop(), /Missing case client-artifact/],
  ['partial', r => r.cases[3].result = 'pending', /menu pending/],
  ['failed case', r => r.cases[5].result = 'fail', /delivery result fail/],
  ['duplicate', r => r.cases.push(r.cases[0]), /duplicate case/],
  ['missing trace', r => r.cases[9].trace = 'missing.log', /empty file for trace/],
  ['empty file', r => r.cases[10].inspection = 'empty.log', /empty file for inspection/],
  ['same client logs', r => r.cases[0].clientB = './clientA.log', /repeated file/],
  ['missing observation', r => r.cases[2].actual = ' ', /missing observation/],
  ['invalid date', r => r.cases[0].utc = '2026-02-30T12:00:00Z', /invalid UTC/],
]) test(label, t => {
  const {report, run} = fixture(t);
  change(report);
  const result = run();
  assert.equal(result.status, 1, result.stderr);
  assert.match(result.stdout, /^INCOMPLETE/);
  assert.match(result.stderr, expected);
});
