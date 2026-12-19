import { readFileSync, realpathSync, statSync } from 'node:fs';
import { dirname, resolve } from 'node:path';

const ids = ['no-player-host', 'dedicated-join', 'private-status', 'menu', 'rejection',
  'delivery', 'reconnect', 'prop-grant', 'restart', 'rpc-recipients', 'client-artifact'];
const filled = x => typeof x === 'string' && x.trim().length > 0;
const issues = [];
let passed = 0;

function validate(report, folder) {
  for (const key of ['build', 'map', 'operator']) {
    if (!filled(report[key])) issues.push('Missing ' + key);
  }
  if (!Array.isArray(report.cases)) throw Error('Expected a cases array');
  const seen = new Set();
  for (const row of report.cases) {
    const id = row?.id;
    if (!ids.includes(id) || seen.has(id)) {
      issues.push('Unknown or duplicate case ' + id);
      continue;
    }
    seen.add(id);
    if (row.result === 'pending') {
      issues.push(id + ' pending');
      continue;
    }
    const before = issues.length;
    const expected = id === 'client-artifact' ? 'artifact' : 'live';
    if (row.mode !== expected) issues.push(id + ' needs ' + expected + ', received ' + row.mode);
    if (row.result !== 'pass') issues.push(id + ' result ' + row.result);
    if (!filled(row.actual)) issues.push(id + ' missing observation');
    if (!filled(row.utc) || !/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$/.test(row.utc)
      || !Number.isFinite(Date.parse(row.utc)) || new Date(row.utc).toISOString() !== row.utc.replace('Z', '.000Z'))
      issues.push(id + ' invalid UTC time');

    const keys = id === 'client-artifact' ? ['inspection'] : ['clientA', 'clientB'];
    if (id !== 'client-artifact' && id !== 'no-player-host') keys.push('server');
    if (id === 'rpc-recipients') keys.push('trace');
    const files = new Set();
    for (const key of keys) {
      try {
        if (!filled(row[key])) throw Error();
        const path = realpathSync(resolve(folder, row[key]));
        const info = statSync(path);
        if (!info.isFile() || !info.size) throw Error();
        if (files.has(path)) issues.push(id + ' repeated file for ' + key);
        files.add(path);
      } catch {
        issues.push(id + ' missing or empty file for ' + key);
      }
    }
    if (before === issues.length) passed++;
  }
  for (const id of ids) if (!seen.has(id)) issues.push('Missing case ' + id);
}

try {
  if (process.argv.length !== 3) throw Error('Usage: node evidence.mjs <report.json>');
  const file = resolve(process.argv[2]);
  validate(JSON.parse(readFileSync(file, 'utf8').replace(/^\uFEFF/, '')), dirname(file));
  for (const issue of issues) console.error(issue);
  console.log((issues.length ? 'INCOMPLETE' : 'COMPLETE') + ' — ' + passed + '/' + ids.length +
    ' evidence records accepted. Manual review required.');
  if (issues.length) process.exitCode = 1;
} catch (error) {
  console.error('Invalid input:', error.message);
  process.exitCode = 2;
}
