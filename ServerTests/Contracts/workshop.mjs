import { readFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const samples = [
  ['Harbor', 'harbor_jobs', 'Harbor Jobs', 'harbor/jobs/dock_clerk.drnjob',
    'JobId', 'harbor.dock_clerk', {DisplayName:48}],
  ['Quayside', 'quayside_notices', 'Quayside Notices', 'quayside/boards/market.drnboard',
    'BoardId', 'quayside.market', {Prompt:48, Heading:80, Message:512}],
];

function requireThat(ok, message) {
  if (!ok) throw Error(message);
}
function json(path) {
  try { return JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, '')); }
  catch (error) { throw Error(path + ' — ' + error.message); }
}

// Enumerate actual names so path case is checked even on Windows.
function* assets(folder, prefix = '') {
  for (const item of readdirSync(folder, {withFileTypes:true})) {
    const path = prefix + item.name;
    if (item.isDirectory()) yield* assets(join(folder, item.name), path + '/');
    else if (/\.(drnjob|drnboard)$/i.test(path)) {
      requireThat(item.isFile(), 'Expected a regular sample file ' + path);
      yield path;
    }
  }
}

function check(root, release) {
  const target = release ?? 'local.darkrp_next';
  if (release !== undefined)
    requireThat(/^(?!local\.)[a-z0-9_]+\.[a-z0-9_]+$/.test(target), 'Expected a non-local release ID');
  const game = json(join(root, 'darkrp_next.sbproj'));
  requireThat(game.Type === 'game' && game.Org + '.' + game.Ident === target,
    'Game identity must match ' + target);
  const packages = new Set([target]);
  const ids = new Set();
  const paths = new Set();
  for (const [name, ident, title, resource, key, expected, fields] of samples) {
    const folder = join(root, 'Examples', 'Addons', name);
    const manifests = readdirSync(folder).filter(f => /\.sbproj$/i.test(f));
    requireThat(manifests.length === 1 && manifests[0] === ident + '.sbproj', name + ' expected one sample manifest');
    const pack = json(join(folder, manifests[0]));
    const id = pack.Org + '.' + pack.Ident;
    requireThat(!packages.has(id.toLowerCase()), name + ' duplicate package ' + id);
    packages.add(id.toLowerCase());
    const orgOK = release ? typeof pack.Org === 'string' && /^(?!local$)[a-z0-9_]+$/.test(pack.Org) : pack.Org === 'local';
    requireThat(orgOK && pack.Ident === ident && pack.Title === title && pack.Type === 'addon'
      && pack.Schema === 1 && pack.IncludeSourceFiles === false, name + ' invalid sample identity or source settings');
    requireThat(pack.Metadata?.ParentPackage === target, name + ' expected parent ' + target);
    requireThat(pack.Resources === resource, name + ' expected Resources ' + resource);
    const dir = join(folder, 'Assets');
    const files = [...assets(dir)];
    requireThat(files.includes(resource), name + ' missing asset ' + resource);
    for (const path of files) {
      requireThat(!paths.has(path.toLowerCase()), name + ' duplicate asset path ' + path);
      paths.add(path.toLowerCase());
      const data = json(join(dir, path));
      const content = path.toLowerCase().endsWith('.drnjob') ? data.JobId : data.BoardId;
      requireThat(typeof content === 'string', path + ' missing content ID');
      requireThat(!ids.has(content.toLowerCase()), name + ' duplicate content ID ' + content);
      ids.add(content.toLowerCase());
      if (path !== resource) continue;
      requireThat(data.SchemaVersion === 1 && data[key] === expected, path + ' expected ' + expected);
      for (const [field, limit] of Object.entries(fields)) {
        const value = data[field];
        requireThat(typeof value === 'string' && value.length && value.length <= limit && value === value.trim()
          && !/[<>\p{Cc}\u2028\u2029]/u.test(value), path + ' invalid ' + field);
      }
    }
    requireThat(files.length === 1, name + ' unexpected additional sample content');
    console.log('PASS', id, '→', target, resource, expected);
  }
}

try {
  const args = process.argv.slice(2);
  const root = args[0] === '--root' ? resolve(args.splice(0, 2)[1]) : fileURLToPath(new URL('../../', import.meta.url));
  requireThat(!args.length || (args.length === 2 && args[0] === '--release'),
    'Usage: node workshop.mjs [--root folder] [--release org.game]');
  check(root, args[1]);
} catch (error) {
  console.error('FAIL Workshop preflight:', error.message);
  process.exitCode = 1;
}
