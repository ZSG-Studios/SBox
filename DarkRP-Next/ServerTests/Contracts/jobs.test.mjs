import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { jobContracts } from './jobs.mjs';

const startup = 'Code/Roleplay/Core/Server/JobCatalogStartup.Server.cs';
const catalog = 'Code/Roleplay/Extensions/AddonJobCatalog.cs';
const original = [startup, catalog].map(path =>
  [path, readFileSync(new URL('../../' + path, import.meta.url), 'utf8')]);

test('current catalog paths with harmless comments and braces', () => {
  const sources = original.map(([path, text]) => [path,
    text.replaceAll(') Refresh();', ') { /* guarded */ Refresh(); }') +
    '\n// AddonJobCatalog.TryRefresh(out var ignored);']);
  assert.deepEqual(jobContracts(sources), { dedicated:true, host:true, dispatch:true, retention:true });
});

test('startup loses server suffix', () => {
  const renamed = original.map(([path, text]) => [path.replace('.Server.cs', '.cs'), text]);
  assert.equal(jobContracts(renamed).dedicated, false);
});

test('second direct catalog refresh outside startup', () => {
  assert.equal(jobContracts([...original, ['Code/Other.cs', 'AddonJobCatalog.TryRefresh(out var error);']]).dispatch, false);
});

// Mutate copies of the two production sources. A stale replacement must fail the test.
for (const [label, key, from, to] of [
  ['missing dedicated guard', 'dedicated', 'Application.IsDedicatedServer && !Game.IsOnMenu', '!Game.IsOnMenu'],
  ['menu startup', 'dedicated', ' && !Game.IsOnMenu', ''],
  ['startup guard only in comment', 'dedicated', 'Application.IsDedicatedServer &&', '/* Application.IsDedicatedServer && */'],
  ['missing host check', 'host', ' && caller?.IsHost == true', ''],
  ['non-dedicated command', 'host', 'Application.IsDedicatedServer && caller', 'caller'],
  ['null caller accepted', 'host', 'caller?.IsHost == true', 'caller?.IsHost != false'],
  ['missing admin flag', 'host', ' | ConVarFlags.Admin', ''],
  ['missing server flag', 'host', 'ConVarFlags.Server | ', ''],
  ['unconditional refresh', 'host', 'caller?.IsHost == true ) Refresh();', 'caller?.IsHost == true ); Refresh();'],
  ['public refresh helper', 'dispatch', 'private static void Refresh()', 'public static void Refresh()'],
  ['failed refresh falls through', 'dispatch', 'return;', ''],
  ['invalid candidate published', 'retention', 'return false;', '{ Current = candidate; return false; }'],
  ['exception clears current', 'retention', 'error = "Job discovery failed', 'Current = Array.Empty<AddonJob>(); error = "Job discovery failed'],
  ['stack trace exposed', 'retention', 'error = "Job discovery failed.";', 'error = $"Job discovery failed: {System.Environment.StackTrace}";'],
  ['failed discovery reports success', 'retention', 'return false;', 'return true;'],
  ['reserved courier removed', 'retention', ', "drn.courier"', ''],
  ['failed approval falls through', 'retention', 'if ( !JobCatalogStartup.TryApprove( candidate, out error ) ) return false;', 'JobCatalogStartup.TryApprove( candidate, out error );'],
  ['no publication on success', 'retention', 'Current = candidate;', ''],
]) test(label, () => {
  const sources = structuredClone(original);
  const row = sources[key === 'retention' ? 1 : 0];
  assert.ok(row[1].includes(from), 'Update fixture target: ' + from);
  row[1] = row[1].replace(from, to);
  assert.equal(jobContracts(sources)[key], false);
});

