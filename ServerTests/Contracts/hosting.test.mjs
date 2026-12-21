import { test } from 'node:test';
import assert from 'node:assert/strict';
import { dedicatedLobby } from './hosting.mjs';

const managerPath = 'Code/GameLoop/GameManager.cs';
const listenerPath = 'Code/Roleplay/Modules/Hosting/DrnHostLobby.cs';
const event = 'Scene.RunEvent<IHostLobbyEvents>(x => x.OnCreatingLobby(e));';
const call = 'Networking.CreateLobby(e.Config);';
const manager = `void ISceneStartup.OnHostInitialize()
{
  if (!Networking.IsActive)
  {
    var e = new HostLobbyEvent
    {
      Config = new Sandbox.Network.LobbyConfig()
      {
        Privacy = Sandbox.Network.LobbyPrivacy.Public,
        MaxPlayers = 32,
        Name = "Lobby",
        DestroyWhenHostLeaves = false
      }
    };
    ${event}
    if (!e.Cancelled && !Networking.IsActive) ${call}
  }
}`;
const listener = `void IHostLobbyEvents.OnCreatingLobby(HostLobbyEvent e)
{
#if SERVER
  if (Application.IsDedicatedServer)
  {
    e.Config = new Sandbox.Network.LobbyConfig { DestroyWhenHostLeaves = true };
    return;
  }
#else
  if (DrnDevSession.Active && !Scene.IsEditor)
  {
    e.Config = DevSessionLobby();
    return;
  }
#endif
  e.Cancel();
}

static Sandbox.Network.LobbyConfig DevSessionLobby() => new()
{
  Name = "Editor session",
  Privacy = Sandbox.Network.LobbyPrivacy.Private,
  Hidden = true,
  MaxPlayers = 1,
  DestroyWhenHostLeaves = true,
};`;

function accepts(startup = manager, policy = listener, other = '') {
  return dedicatedLobby([[managerPath, startup], [listenerPath, policy], ['Code/Roleplay/Other.cs', other]]);
}

test('patch 0002 startup delegates lobby policy to the listener', () => assert.ok(accepts()));
test('CRLF, comments and diagnostic text do not introduce new calls', () => {
  const startup = manager.replace(event, '/* allow policy to decide */ ' + event).replaceAll('\n', '\r\n');
  assert.ok(accepts(startup, listener.replaceAll('\n', '\r\n'),
    '// Networking.CreateLobby()\nLog.Info("CreateLobby(");'));
});

for (const [name, startup] of [
  ['missing call', manager.replace(call, '')],
  ['missing listener dispatch', manager.replace(event, '')],
  ['listener dispatch after creation', manager.replace(event, '').replace(call, call + event)],
  ['active networking at entry', manager.replace('if (!Networking.IsActive)', 'if (Networking.IsActive)')],
  ['active networking after dispatch', manager.replace('!e.Cancelled && !Networking.IsActive', '!e.Cancelled')],
  ['ignores cancellation', manager.replace('!e.Cancelled && ', '')],
  ['either condition sufficient', manager.replace('&&', '||')],
  ['ignores listener config', manager.replace(call, 'Networking.CreateLobby(default);')],
  ['second call in manager', manager + '\n' + call],
]) test(name, () => assert.equal(accepts(startup), false));

for (const [name, policy] of [
  ['missing listener', ''],
  ['client-visible dedicated branch', listener.replace('#if SERVER', '#if CLIENT')],
  ['broadened boundary', listener.replace('#if SERVER', '#if SERVER || CLIENT')],
  ['missing dedicated check', listener.replace('Application.IsDedicatedServer', 'true')],
  ['inverted dedicated check', listener.replace('Application.IsDedicatedServer', '!Application.IsDedicatedServer')],
  ['dedicated lobby survives host exit', listener.replace('DestroyWhenHostLeaves = true', 'DestroyWhenHostLeaves = false')],
  ['dev session gate removed', listener.replace('DrnDevSession.Active && ', '')],
  ['dev lobby allowed in editor scene', listener.replace(' && !Scene.IsEditor', '')],
  ['dev lobby is public', listener.replace('LobbyPrivacy.Private', 'LobbyPrivacy.Public')],
  ['dev lobby is visible', listener.replace('Hidden = true', 'Hidden = false')],
  ['dev lobby permits guests', listener.replace('MaxPlayers = 1', 'MaxPlayers = 2')],
  ['dev lobby survives host exit', listener.replace(/DestroyWhenHostLeaves = true,(?=\n};)/, 'DestroyWhenHostLeaves = false,')],
  ['ineligible listener leaves lobby open', listener.replace('e.Cancel();', '')],
  ['ineligible listener cancels only on clients', listener.replace('#endif\n  e.Cancel();', '  e.Cancel();\n#endif')],
]) test(name, () => assert.equal(accepts(manager, policy), false));

test('additional lobby in another file', () => assert.equal(accepts(manager, listener, call), false));
test('additional roleplay lobby listener', () => {
  assert.equal(accepts(manager, listener, 'class Extra : IHostLobbyEvents {}'), false);
});
