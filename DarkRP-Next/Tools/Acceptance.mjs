// Structural evidence intake only. The operator must still review the recordings.
import { readFileSync, realpathSync, statSync, writeFileSync, renameSync } from 'node:fs';
import { dirname, isAbsolute, relative, resolve, sep } from 'node:path';
import { randomUUID } from 'node:crypto';

const text = file => readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
const filled = value => typeof value === 'string' && value.trim() !== '';
const check = (valid, message) => { if (!valid) throw Error(message); };
const template = JSON.parse(text(new URL('../Docs/QA/Acceptance.template.json', import.meta.url)));
const plan = text(new URL('../Docs/Plan.md', import.meta.url));
const definitions = new Map();
function define(id, mode, files, scope) {
  check(!definitions.has(id), 'Duplicate acceptance requirement ' + id);
  definitions.set(id, { id, mode, files, scope });
}
const common = ['id', 'result', 'mode', 'utc', 'actual'];
for (const row of template.cases) {
  define(row.id, row.id === 'client-artifact' ? 'artifact' : 'live',
    Object.keys(row).filter(key => !common.includes(key)), 'QA multiplayer');
}
const paired = ['clientA', 'clientB', 'server'];
for (const [id, scope] of Object.entries({
  'forced-respawn': 'Owner respawn and late join',
  'private-payments': 'Paired balances and observer privacy',
  'purchase-recovery': 'Single entitlement after interrupted confirmation and restart',
  'property-recovery': 'Competing buyers, settlement, caps and shared access after restart',
  'food-reconnect': 'One debit, duplicate rejection, reconnect and restart',
  'clean-addons': 'Clean packaged client mount, job, notice, rollback and unload',
  'load-64': '64 participants, server frame times, salary and storage latency',
  'standalone': 'Separate standalone package qualification'
})) define(id, 'live', [...paired, 'trace'], scope);
for (const line of plan.split(/\r?\n/)) {
  const [, area, , scenario] = line.split('|').map(s => s.trim());
  if (!line.startsWith('|') || !scenario || area === 'Owner area' || area.startsWith('-')) continue;
  define('plan-' + area.toLowerCase().replace(/[^a-z0-9]+/g, '-'), 'live', paired, scenario);
}

function validate(row, spec, folder) {
  const bad = reason => spec.id + ': ' + reason;
  check(Object.keys(row).every(k => common.includes(k) || spec.files.includes(k)), bad('unknown field'));
  check(['pending', 'fail', 'pass'].includes(row.result), bad('invalid result'));
  check(Object.values(row).every(value => typeof value === 'string'), bad('invalid field type'));
  if (row.result !== 'pass') return row.result;
  check(row.mode === spec.mode, bad('wrong evidence mode'));
  check(filled(row.actual) && !/^(pending|n\/a|todo|unknown|simulated|offline|placeholder)\b/i.test(row.actual.trim()), bad('missing observation'));
  const when = Date.parse(row.utc);
  check(Number.isFinite(when) && when <= Date.now() &&
    new Date(when).toISOString().replace('.000Z', 'Z') === row.utc &&
    /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$/.test(row.utc), bad('invalid UTC'));
  const files = new Set();
  for (const key of spec.files) {
    const path = row[key];
    check(filled(path) && !isAbsolute(path) && !path.includes(':') && !path.split(/[\\/]/).includes('..'), bad('invalid ' + key));
    const file = realpathSync(resolve(folder, path));
    const rel = relative(folder, file);
    check(!isAbsolute(rel) && !rel.startsWith('..' + sep), bad('outside evidence folder'));
    const info = statSync(file, { bigint: true });
    const identity = info.dev + ':' + info.ino;
    check(info.isFile() && info.size > 0n && !files.has(identity), bad('missing or repeated ' + key));
    files.add(identity);
  }
  return 'accepted';
}

try {
  const [digest, output, source, ...extra] = process.argv.slice(2);
  check(/^[a-f0-9]{64}$/i.test(digest) && output && !extra.length, 'Expected digest, output path and optional evidence report');
  const report = source ? JSON.parse(text(source)) : template;
  check(report && Array.isArray(report.cases) && Object.keys(report).every(k => ['build','map','operator','cases'].includes(k)), 'Invalid report or unsupported completion claim');
  check(['build','map','operator'].every(k => typeof report[k] === 'string'), 'Invalid report metadata');
  const fresh = report.build.toLowerCase() === digest.toLowerCase();
  const results = new Map();
  for (const row of report.cases) {
    check(row && definitions.has(row.id) && !results.has(row.id), 'Unknown or duplicate case');
    if (row.result === 'pass') check([report.build,report.map,report.operator].every(filled), 'Missing run metadata');
    results.set(row.id, validate(row, definitions.get(row.id), source && realpathSync(dirname(resolve(source)))));
  }
  const cases = Array.from(definitions.values(), spec => {
    const result = results.get(spec.id);
    const reason = !result ? 'missing' : result !== 'accepted' ? result : !fresh ? 'stale' : 'manual review';
    return { ...spec, status: reason === 'manual review' ? 'accepted' : 'pending', reason };
  });
  const accepted = cases.filter(row => row.status === 'accepted').length;
  const pending = cases.length - accepted;
  const out = resolve(output);
  check(!source || out !== resolve(source), 'Output must differ from report');
  const temp = out + '.' + randomUUID();
  writeFileSync(temp, JSON.stringify({ digest, cases, pending, accepted, manualReviewRequired: true }, null, 2) + '\n', {flag:'wx'});
  renameSync(temp, out);
  console.log('Acceptance evidence: ' + accepted + ' records accepted, ' + pending + ' pending. Manual review required. ' + out);
} catch (error) {
  console.error('Invalid acceptance evidence:', error.message);
  process.exitCode = 1;
}
