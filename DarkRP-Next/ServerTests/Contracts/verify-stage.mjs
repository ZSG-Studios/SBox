// Read-only verification of a StageDedicated.ps1 directory and sibling manifest.
import { createHash } from 'node:crypto';
import { closeSync, lstatSync, openSync, readFileSync, readSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const project = 'darkrp_next.sbproj';
const digest = bytes => createHash('sha256').update(bytes).digest('hex');
const buffer = Buffer.allocUnsafe(256 * 1024);

function hashFile(file) {
  const hash = createHash('sha256');
  const fd = openSync(file, 'r');
  try {
    let count;
    while ((count = readSync(fd, buffer, 0, buffer.length, null)) > 0)
      hash.update(buffer.subarray(0, count));
    return hash.digest('hex');
  } finally { closeSync(fd); }
}

function parse(bytes) {
  const lines = new TextDecoder('utf-8', {fatal:true}).decode(bytes).split(/\r?\n/);
  if (lines.at(-1) === '') lines.pop();
  const expected = new Map();
  const seen = new Set();
  for (const [index, line] of lines.entries()) {
    const match = /^([a-f0-9]{64})  (.+)$/i.exec(line);
    if (!match) throw Error('Malformed manifest line ' + (index + 1));
    const [, hash, path] = match;
    if ((path !== project && !/^(Code|Assets|Localization|ProjectSettings)\//.test(path))
      || /[\\:\x00-\x1f]/.test(path) || path.split('/').some(part => !part || /[. ]$/.test(part))
      || /(^|\/)(obj|bin|\.git|\.vs|\.drn-data|\.reference)\/|\.(csproj|user|slnx|pdb)$/i.test(path))
      throw Error('Invalid staged path at line ' + (index + 1));
    const key = path.toLowerCase();
    if (seen.has(key)) throw Error('Duplicate manifest path ' + path);
    seen.add(key);
    expected.set(path, hash.toLowerCase());
  }
  if (!expected.size) throw Error('Empty manifest');
  return expected;
}

// Only open paths found by enumerating the directory. Never follow manifest paths.
function* files(folder, prefix = '') {
  for (const item of readdirSync(folder, {withFileTypes:true})) {
    const path = prefix + item.name;
    const full = join(folder, item.name);
    if (item.isDirectory()) yield* files(full, path + '/');
    else if (item.isFile()) yield [path, full];
    else throw Error('Linked or non-regular entry ' + path);
  }
}

function verify(root, expectedPackage) {
  const manifest = root + '.sha256';
  if (!lstatSync(root).isDirectory() || !lstatSync(manifest).isFile())
    throw Error('Expected a regular snapshot directory and sibling manifest');
  const bytes = readFileSync(manifest);
  const expected = parse(bytes);
  const actual = new Set();
  let metadata;
  for (const [path, file] of files(root)) {
    if (!expected.has(path)) throw Error('Unexpected file ' + path);
    const data = path === project ? readFileSync(file) : null;
    if ((data ? digest(data) : hashFile(file)) !== expected.get(path))
      throw Error('SHA256 mismatch ' + path);
    if (data) metadata = JSON.parse(data.toString('utf8').replace(/^\uFEFF/, ''));
    actual.add(path);
  }
  for (const path of expected.keys()) if (!actual.has(path)) throw Error('Missing file ' + path);
  if (metadata?.Metadata?.LaunchMode !== 'DedicatedServerOnly' || metadata.IncludeSourceFiles !== false)
    throw Error('Missing project or invalid dedicated launch/source settings');
  if (expectedPackage !== undefined && (metadata.Type !== 'game'
    || typeof metadata.Org !== 'string' || typeof metadata.Ident !== 'string'
    || metadata.Org + '.' + metadata.Ident !== expectedPackage))
    throw Error('Dedicated project does not match the expected game package.');
  for (const path of ['Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs',
    'ProjectSettings/Networking.config', 'Assets/' + metadata.Metadata.StartupScene])
    if (!actual.has(path)) throw Error('Missing required staged file ' + path);
  console.log('PASS', actual.size, 'files verified against', manifest);
  console.log('Manifest SHA256', digest(bytes));
}

try {
  const [directory, flag, expectedPackage] = process.argv.slice(2);
  if (!directory?.trim() || (process.argv.length !== 3 &&
    (process.argv.length !== 5 || flag !== '--expected-package' || !/^[^.\s]+\.[^.\s]+$/.test(expectedPackage))))
    throw Error('Usage: node verify-stage.mjs <snapshot-directory> [--expected-package <org.ident>]');
  verify(resolve(directory), expectedPackage);
} catch (error) {
  console.error('FAIL', error.message);
  process.exitCode = 1;
}
