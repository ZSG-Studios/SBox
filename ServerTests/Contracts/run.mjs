import { spawnSync } from 'node:child_process';
import { readdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const cwd = fileURLToPath(new URL('.', import.meta.url));
const fixtures = readdirSync(cwd).filter(name => name.endsWith('.test.mjs')).sort();
function run(label, args) {
  console.log('Offline — ' + label);
  const result = spawnSync(process.execPath, args, { cwd, stdio: 'inherit' });
  if (result.status !== 0) {
    console.error(label, result.error?.message ?? result.signal ?? 'failed');
    process.exitCode = 1;
  }
}

run('source contracts', ['check.mjs']);
run('Workshop samples', ['workshop.mjs']);
for (const name of ['hosting.test.mjs', 'evidence.test.mjs', 'acceptance-gap.test.mjs', 'jobs.test.mjs', 'workshop.test.mjs', 'maps.test.mjs', 'verify-stage.test.mjs']) {
  if (fixtures.includes(name)) continue;
  console.error('Missing ' + name);
  process.exitCode = 1;
}
if (fixtures.length) run('fixtures', ['--test', ...fixtures]);





