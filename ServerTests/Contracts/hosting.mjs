// Pin the single startup path. Review changes to its shape alongside the fixtures.
export function dedicatedLobby(sources) {
  let manager = '';
  let handler = '';
  let calls = 0;
  for (const [path, source] of sources) {
    const code = source.replace(/\/\*[\s\S]*?\*\/|\/\/[^\r\n]*|"""+[\s\S]*?"""+|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"/g, ' ');
    calls += (code.match(/\bCreateLobby\s*\(/g) ?? []).length;
    if (path === 'Code/GameLoop/GameManager.cs') manager = code;
    if (path === 'Code/Roleplay/Modules/Hosting/DrnHostLobby.cs') handler = code;
    else if (path.startsWith('Code/Roleplay/') && /\bIHostLobbyEvents\b/.test(code)) return false;
  }

  // Sandbox patch 0002 sends its proposed config through the listener before opening the lobby.
  const compact = source => source.replace(/\s+/g, '');
  if (calls !== 1 || !compact(manager).includes(
    'voidISceneStartup.OnHostInitialize(){if(!Networking.IsActive){' +
    'vare=newHostLobbyEvent{Config=newSandbox.Network.LobbyConfig(){' +
    'Privacy=Sandbox.Network.LobbyPrivacy.Public,MaxPlayers=32,Name=,DestroyWhenHostLeaves=false}};' +
    'Scene.RunEvent<IHostLobbyEvents>(x=>x.OnCreatingLobby(e));' +
    'if(!e.Cancelled&&!Networking.IsActive)Networking.CreateLobby(e.Config);}}'
  )) return false;

  const policy = handler.match(/void\s+IHostLobbyEvents\.OnCreatingLobby\s*\(\s*HostLobbyEvent\s+e\s*\)\s*\{\s*^\s*#if[ \t]+SERVER[ \t]*$([^#]*)^\s*#else[ \t]*$([^#]*)^\s*#endif[ \t]*$\s*e\.Cancel\(\);\s*\}/m);
  if (!policy) return false;
  return compact(policy[1]) === 'if(Application.IsDedicatedServer){e.Config=newSandbox.Network.LobbyConfig{DestroyWhenHostLeaves=true};return;}' &&
    compact(policy[2]) === 'if(DrnDevSession.Active&&!Scene.IsEditor){e.Config=DevSessionLobby();return;}' &&
    compact(handler).includes('DevSessionLobby()=>new(){Name=,Privacy=Sandbox.Network.LobbyPrivacy.Private,Hidden=true,MaxPlayers=1,DestroyWhenHostLeaves=true,};');
}
