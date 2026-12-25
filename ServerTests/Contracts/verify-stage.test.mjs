import '../data-folder.mjs';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, readdirSync, mkdirSync, mkdtempSync, rmSync, writeFileSync, statSync, symlinkSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { tmpdir } from 'node:os';
import { fileURLToPath } from 'node:url';

const cli = fileURLToPath(new URL('verify-stage.mjs', import.meta.url));
const project = 'darkrp_next.sbproj';
const scene = 'Assets/scenes/test map.scene';
const network = 'ProjectSettings/Networking.config';
const large = 'Localization/sample.bin';
const hash = data => createHash('sha256').update(data).digest('hex').toUpperCase();

function stage(t, setup = () => {}) {
  const folder = mkdtempSync(join(tmpdir(), 'drn stage-'));
  t.after(() => rmSync(folder, {recursive:true, force:true}));
  const root = join(folder, 'snapshot');
  const manifest = root + '.sha256';
  const path = name => join(root, name);
  const metadata = {IncludeSourceFiles:false, Metadata:{LaunchMode:'DedicatedServerOnly', StartupScene:'scenes/test map.scene'}};
  const entries = new Map([[scene, 'scene'], [network, '{}'], [large, Buffer.alloc(524301, 12)],
    ['Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs', 'test']]);
  setup(entries, metadata);
  entries.set(project, JSON.stringify(metadata));
  const lines = [];
  for (const [name, data] of entries) {
    mkdirSync(dirname(path(name)), {recursive:true});
    writeFileSync(path(name), data);
    lines.push(hash(data) + '  ' + name);
  }
  function save() { writeFileSync(manifest, '\uFEFF' + lines.join('\r\n') + '\r\n'); }
  save();
  function run(error, ...args) {
    const result = spawnSync(process.execPath, [cli, root, ...args], {encoding:'utf8'});
    assert.equal(result.status, error ? 1 : 0, result.stderr);
    if (error) assert.match(result.stderr, error);
    else assert.match(result.stdout, /PASS 5 files verified/);
  }
  return {folder, manifest, path, lines, save, run};
}

test('BOM, CRLF, spaces and multi-buffer SHA256 with no writes', t => {
  const {run, manifest, path} = stage(t);
  const times = () => [manifest, path(project), path(scene), path(large)].map(p => statSync(p).mtimeMs);
  const before = times();
  run();
  assert.deepEqual(times(), before);
});

for (const [label, change, error] of [
  ['missing listed asset', f => rmSync(f.path(scene)), /Missing file/],
  ['stale hash with unchanged size', f => writeFileSync(f.path(scene), 'stale'), /SHA256 mismatch/],
  ['unexpected file', f => writeFileSync(f.path('Assets/extra'), ''), /Unexpected file/],
  ['missing manifest', f => rmSync(f.manifest), /ENOENT/],
  ['empty manifest', f => writeFileSync(f.manifest, ''), /Empty manifest/],
  ['duplicate path', f => { f.lines.push(f.lines[0]); f.save(); }, /Duplicate manifest/],
  ['case collision', f => { f.lines.push(f.lines[0].replace('test map', 'TEST MAP')); f.save(); }, /Duplicate manifest/],
  ['invalid digest', f => { f.lines[0] = 'bad'; f.save(); }, /Malformed manifest/],
  ['noncanonical path', f => { f.lines.push(hash('') + '  Code/../other'); f.save(); }, /Invalid staged path/],
  ['linked directory', f => {
    // Keep the directory outside the snapshot without linking back to an ancestor.
    const target = join(f.folder, 'outside');
    mkdirSync(target);
    symlinkSync(target, f.path('linked'), process.platform === 'win32' ? 'junction' : 'dir');
    const link = readdirSync(f.path(''), {withFileTypes:true}).find(entry => entry.name === 'linked');
    assert.ok(link?.isSymbolicLink());
    assert.ok(statSync(f.path('linked')).isDirectory());
  }, /Linked or non-regular/],
]) test(label, t => {
  const fixture = stage(t);
  change(fixture);
  fixture.run(error);
});

const game = {Type:'game', Org:'local', Ident:'darkrp_next'};
const flag = '--expected-package';
const expected = 'local.darkrp_next';
const mismatch = /does not match the expected game package/;

test('package pin is optional for metadata without identity', t => {
  const {run} = stage(t);
  run();
  run(mismatch, flag, expected);
});

test('matching game still requires its sealed files', t => {
  const {run, path} = stage(t, (_, metadata) => Object.assign(metadata, game));
  run(null, flag, expected);
  run(mismatch, flag, 'local.other');
  run(mismatch, flag, 'Local.darkrp_next');
  run(mismatch, flag, 'local.DarkRP_Next');
  writeFileSync(path(scene), 'stale');
  run(/SHA256 mismatch/, flag, expected);
});

test('explicit game identity is not hardcoded', t => {
  const {run} = stage(t, (_, metadata) => Object.assign(metadata, game, {Org:'Other', Ident:'Test'}));
  run(null, flag, 'Other.Test');
});

for (const [label, fields, value = expected] of [
  ['wrong project type', {Type:'addon'}],
  ['wrong type case', {Type:'Game'}],
  ['missing type', {Type:undefined}],
  ['array type', {Type:['game']}],
  ['numeric organization', {Org:42}, '42.darkrp_next'],
  ['array identifier', {Ident:['darkrp_next']}],
  ['null identifier', {Ident:null}, 'local.null'],
  ['missing organization', {Org:undefined}, 'undefined.darkrp_next']
]) test('package pin rejects ' + label, t =>
  stage(t, (_, metadata) => Object.assign(metadata, game, fields)).run(mismatch, flag, value));

test('package option requires exactly two nonblank parts and no extra arguments', t => {
  const {run} = stage(t, (_, metadata) => Object.assign(metadata, game));
  for (const value of ['', 'local', '.game', 'local.', 'a.b.c', 'local. game', 'local.game\n', ' local.game'])
    run(/Usage:/, flag, value);
  run(/Usage:/, flag);
  run(/Usage:/, '--unknown', expected);
  run(/Usage:/, flag, expected, flag, expected);
});

// Run the real staging script against the same disposable five-file tree as the verifier.
for (const [label, pinned, change, rejection] of [
  ['legacy project without identity', false, data => data],
  ['matching game', true, data => data],
  ['array Type', true, data => ({...data, Type:['game']}), /expected game package/],
  ['array root', false, data => [data], /dedicated launch mode/],
  ['array root with pin', true, data => [data], /dedicated launch mode|expected game package/],
  ['numeric source flag', false, data => ({...data, IncludeSourceFiles:0}), /dedicated launch mode/],
  ['string source flag', true, data => ({...data, IncludeSourceFiles:'false'}), /dedicated launch mode/]
]) test('StageDedicated ' + label, t => {
  let input;
  const {folder, path} = stage(t, (_, metadata) => {
    input = change(pinned ? {...metadata, ...game} : metadata);
  });
  writeFileSync(path(project), JSON.stringify(input));
  mkdirSync(path('Tools'));
  const script = path('Tools/StageDedicated.ps1');
  copyFileSync(new URL('../../Tools/StageDedicated.ps1', import.meta.url), script);
  writeFileSync(path('Tools/DataRoot.ps1'), 'function Get-DrnData { Join-Path $env:TEMP drn-platform/dedicated }');
  const temp = join(folder, 'temp');
  mkdirSync(temp);
  const result = spawnSync('pwsh', ['-NoProfile', '-NonInteractive', '-File', script,
    ...(pinned ? ['-ExpectedPackage', expected] : [])], {
    cwd:path(''),
    encoding:'utf8',
    env:{...process.env, TEMP:temp, TMP:temp, TMPDIR:temp}
  });
  if (result.error?.code === 'ENOENT') return t.skip('PowerShell 7 required for staging integration');
  assert.ifError(result.error);
  const output = join(temp, 'drn-platform', 'dedicated');
  assert.equal(existsSync(path('.drn-data')), false, 'staging wrote inside the project');
  if (rejection) {
    assert.equal(result.status, 1, result.stderr);
    assert.match(result.stderr, rejection);
    assert.equal(existsSync(output), false, 'invalid input created a snapshot');
    return;
  }
  assert.equal(result.status, 0, result.stderr);
  // One fixed folder, replaced by each run, with its manifest beside it.
  const verified = spawnSync(process.execPath, [cli, output,
    ...(pinned ? [flag, expected] : [])], {encoding:'utf8'});
  assert.equal(verified.status, 0, verified.stderr);
  assert.match(verified.stdout, /PASS 5 files verified/);
});

test('required network file absent from both inventory and manifest', t =>
  stage(t, files => files.delete(network)).run(/Missing required staged file/));
test('excluded output listed and present', t =>
  stage(t, files => files.set('Code/obj/test.cs', 'test')).run(/Invalid staged path/));
test('matching hashes with player hosting enabled', t =>
  stage(t, (_, project) => project.Metadata.LaunchMode = 'Other').run(/invalid dedicated/));
test('matching hashes with sources enabled', t =>
  stage(t, (_, project) => project.IncludeSourceFiles = true).run(/invalid dedicated/));
