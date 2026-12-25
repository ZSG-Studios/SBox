import '../data-folder.mjs';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const cli = fileURLToPath(new URL('workshop.mjs', import.meta.url));
const game = 'darkrp_next.sbproj';
const harbor = 'Examples/Addons/Harbor/harbor_jobs.sbproj';
const quay = 'Examples/Addons/Quayside/quayside_notices.sbproj';
const job = 'Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob';
const board = 'Examples/Addons/Quayside/Assets/quayside/boards/market.drnboard';
const release = ['--release', 'example.darkrp_next'];

function fixture(t) {
  const root = mkdtempSync(join(tmpdir(), 'drn packs-'));
  t.after(() => rmSync(root, {recursive:true, force:true}));
  const path = name => join(root, name);
  for (const file of [game, harbor, quay, job, board]) {
    mkdirSync(dirname(path(file)), {recursive:true});
    copyFileSync(new URL('../../' + file, import.meta.url), path(file));
  }
  function edit(file, changes) {
    const data = JSON.parse(readFileSync(path(file), 'utf8').replace(/^\uFEFF/, ''));
    writeFileSync(path(file), JSON.stringify({...data, ...changes}));
  }
  function run(args, failure) {
    const result = spawnSync(process.execPath, [cli, '--root', root, ...args], {encoding:'utf8'});
    assert.equal(result.status, failure ? 1 : 0, result.stderr);
    if (failure) assert.match(result.stderr, failure);
    else assert.equal(result.stdout.match(/^PASS /gm)?.length, 2);
  }
  return {path, edit, run};
}

test('local samples cannot claim a release target', t => {
  const {run} = fixture(t);
  run([]);
  run(release, /Game identity/);
  run(['--release','local.darkrp_next'], /non-local release/);
});

test('release requires matching game, non-local packs and exact parents', t => {
  const {edit, run} = fixture(t);
  edit(game, {Org:'example'});
  run([], /Game identity/);
  run(release, /Harbor invalid sample identity/);
  for (const file of [harbor, quay]) edit(file, {Org:'publisher', Metadata:{ParentPackage:release[1]}});
  run(release);
  edit(quay, {Metadata:{ParentPackage:'local.darkrp_next'}});
  run(release, /Quayside expected parent/);
});

for (const [label, file, changes, expected] of [
  ['wrong parent', harbor, {Metadata:{ParentPackage:'local.other'}}, /Harbor expected parent/],
  ['missing parent', quay, {Metadata:{}}, /Quayside expected parent/],
  ['duplicate identity', quay, {Ident:'harbor_jobs'}, /duplicate package/],
  ['wrong pack type', harbor, {Type:'game'}, /invalid sample identity/],
  ['source included', quay, {IncludeSourceFiles:true}, /source settings/],
  ['wrong reference', harbor, {Resources:'other.drnjob'}, /expected Resources/],
  ['wrong board ID', board, {BoardId:'quayside.other'}, /expected quayside.market/],
  ['wrong job ID', job, {JobId:'drn.citizen'}, /expected harbor.dock_clerk/],
  ['wrong schema', board, {SchemaVersion:2}, /expected quayside.market/],
  ['empty prompt', board, {Prompt:' '}, /invalid Prompt/],
  ['invalid job text', job, {DisplayName:'<name>'}, /invalid DisplayName/],
]) test(label, t => {
  const {edit, run} = fixture(t);
  edit(file, changes);
  run([], expected);
});

for (const file of [job, board]) {
  test('absent ' + file, t => {
    const {path, run} = fixture(t);
    rmSync(path(file));
    run([], /missing asset/);
  });
  test('duplicate content ' + file, t => {
    const {path, run} = fixture(t);
    copyFileSync(path(file), path(file.replace(/\/[^/]+\./, '/copy.')));
    run([], /duplicate content ID/);
  });
}
