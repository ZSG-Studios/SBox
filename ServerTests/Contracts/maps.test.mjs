import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { mapContracts } from './maps.mjs';

const sources = ['Core/Server/MapSettingsStartup.Server.cs', 'Configuration/RpConfig.Server.cs']
  .map(name => 'Code/Roleplay/' + name)
  .map(path => [path, readFileSync(new URL('../../' + path, import.meta.url), 'utf8').replaceAll('\r\n', '\n')]);

test('current startup and configuration contracts', () => {
  assert.deepEqual(mapContracts(sources), {dedicated:true, source:true, invalidate:true});
});
test('startup moved into client compilation', () => {
  const moved = sources.map(([path, text]) => [path.replace('Startup.Server.cs', 'Startup.cs'), text]);
  assert.equal(mapContracts(moved).dedicated, false);
});
test('second map selection outside dedicated startup', () => {
  assert.equal(mapContracts([...sources, ['Code/Client.cs', 'RpConfig.SelectMap(requested);']]).source, false);
});

for (const [label, key, from, to] of [
  ['client execution', 'dedicated', '!Application.IsDedicatedServer || ', ''],
  ['menu execution', 'dedicated', ' || Game.IsOnMenu', ''],
  ['requested map instead of loaded fallback', 'source', 'map?.MapName', 'Game.LaunchMap'],
  ['unloaded included', 'source', ' || !map.IsLoaded', ''],
  ['scenery included', 'source', '!map.UseMapFromLaunch || ', ''],
  ['ambiguity hidden', 'source', 'if ( selected is not null ) return null;', ''],
  ['stale map on empty scene', 'source', 'MapInstance selected = null;', 'MapInstance selected = previousMap;'],
  ['loading scene reads settings', 'source', 'deferred = Scene.IsLoading;', 'deferred = false;'],
  ['skip invalidation', 'source', 'if ( replaced )\n\t\t\t{\n\t\t\t\tRpConfig.DeferMapSelection();', 'if ( replaced )\n\t\t\t{'],
  ['pending map repeatedly deferred', 'source', 'if ( !deferred ) RpConfig.DeferMapSelection();', 'RpConfig.DeferMapSelection();'],
  ['missing map reads defaults', 'source', 'if ( string.IsNullOrEmpty( id ) )', 'if ( false )'],
  ['unvalidated binding logged', 'source', 'else if ( RpConfig.ValidatedSettingsForMap( id ) is not null )', 'else'],
  ['admit stale map', 'source', 'ReferenceEquals( boundMap, LaunchMap() )', 'true'],
  ['deferred read can publish', 'invalidate', 'latestReload = new object();', ''],
  ['pending reload can probe', 'invalidate', 'if ( awaitingMap ) return false;', ''],
  ['garage callback supersedes reload', 'invalidate', 'if ( !ReferenceEquals( latestReload, attempt ) ) return false;', ''],
  ['destroyed map included', 'source', '!map.IsValid() || ', ''],
  ['inactive map included', 'source', '!map.Active || ', ''],
  ['foreign map included', 'source', 'map.Scene != Scene || ', ''],
  ['same-name replacement accepted', 'source', '!ReferenceEquals( map, LaunchMap() ) || ', ''],
  ['changed map name accepted', 'source', ' || map.MapName != id', ''],
  ['older startup can supersede newer selection', 'source', 'if ( latestStartup != attempt ) return;', ''],
  ['older startup invalidates new selection after read', 'source', 'if ( latestStartup != attempt ) return;\n\t\t\tvar replaced', 'var replaced'],
  ['stale snapshot', 'invalidate', 'if ( next != selectedMap ) Current = null;', ''],
  ['same-map snapshot erased', 'invalidate', 'if ( next != selectedMap ) Current = null;', 'Current = null;'],
  ['invalid map reuses defaults', 'invalidate', 'if ( map == "" )', 'if ( false )'],
  ['wrong map candidate', 'invalidate', 'var map = selectedMap;', 'var map = Game.LaunchMap;'],
  ['publish after failed validation', 'invalidate', '!TryReadCandidate( preview: false, out var candidate ) || ', ''],
  ['publish superseded candidate', 'invalidate', ' || !ReferenceEquals( latestReload, attempt )', ''],
  ['keep authorization on failed reload', 'invalidate', 'latestReloadAccepted = false;', ''],
  ['inherit pending discard across base-only reload', 'invalidate',
    'if ( ActiveMapSettings is { } previous ) candidate.InheritDiscardContinuity( previous );',
    'if ( Current is { } previous ) candidate.InheritDiscardContinuity( previous );'],
]) test(label, () => {
  const copy = structuredClone(sources);
  const row = copy[key === 'invalidate' ? 1 : 0];
  assert.ok(row[1].includes(from), 'Update fixture target ' + from);
  row[1] = row[1].replace(from, to);
  assert.equal(mapContracts(copy)[key], false);
});
