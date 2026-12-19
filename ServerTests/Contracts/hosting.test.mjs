import { test } from 'node:test';
import assert from 'node:assert/strict';
import { dedicatedLobby } from './hosting.mjs';

const guard = 'if ( Application.IsDedicatedServer && !Networking.IsActive )';
const call = 'Networking.CreateLobby( new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = true } );';
const valid = `void ISceneStartup.OnHostInitialize()
{
#if SERVER
    ${guard}
        ${call}
#endif
}`;
function accepts(source, other = '') {
  return dedicatedLobby([['Code/GameLoop/GameManager.cs', source], ['Code/Other.cs', other]]);
}

test('current dedicated startup', () => assert.ok(accepts(valid)));
test('braces, CRLF, comments and diagnostic text', () => {
  const braced = valid.replace(call, '{ /* only once */ ' + call + ' }').replaceAll('\n', '\r\n');
  assert.ok(accepts(braced, '// Networking.CreateLobby()\nLog.Info("CreateLobby(");'));
});

for (const [name, source] of [
  ['missing call', valid.replace(call, '')],
  ['client-visible startup', valid.replace('#if SERVER', '').replace('#endif', '')],
  ['broadened boundary', valid.replace('SERVER', 'SERVER || CLIENT')],
  ['wrong branch', valid.replace(guard, '#else\n' + guard)],
  ['boundary ends before call', valid.replace('#endif', '').replace(call, '#endif\n' + call)],
  ['missing dedicated check', valid.replace(guard, 'if (!Networking.IsActive)')],
  ['inverted dedicated check', valid.replace('Application', '!Application')],
  ['active networking allowed', valid.replace('&& !Networking.IsActive', '')],
  ['either condition sufficient', valid.replace('&&', '||')],
  ['detached guard', valid.replace(guard, guard + ';')],
  ['commented guard', valid.replace(guard, '// ' + guard)],
  ['migration enabled', valid.replace('true', 'false')],
  ['second call after boundary', valid + '\n' + call],
]) test(name, () => assert.equal(accepts(source), false));

test('additional lobby in another file', () => assert.equal(accepts(valid, call), false));
