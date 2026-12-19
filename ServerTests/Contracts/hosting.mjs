// Pin the single startup path. Review changes to its shape alongside the fixtures.
export function dedicatedLobby(sources) {
  let manager = '';
  let calls = 0;
  for (const [path, source] of sources) {
    const code = source.replace(/\/\*[\s\S]*?\*\/|\/\/[^\r\n]*|"""+[\s\S]*?"""+|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"/g, ' ');
    calls += (code.match(/\bCreateLobby\s*\(/g) ?? []).length;
    if (path === 'Code/GameLoop/GameManager.cs') manager = code;
  }

  // Check whole directive lines before removing whitespace so SERVER || CLIENT
  // and unrelated SERVER blocks cannot satisfy the contract.
  const startup = manager.match(/\bvoid\s+ISceneStartup\s*\.\s*OnHostInitialize\s*\(\s*\)\s*\{\s*^\s*#\s*if[ \t]+SERVER[ \t]*$([^#]*)^\s*#\s*endif[ \t]*$\s*\}/m);
  if (calls !== 1 || !startup) return false;

  const body = startup[1].replace(/\s+/g, '');
  const guard = 'if(Application.IsDedicatedServer&&!Networking.IsActive)';
  if (!body.startsWith(guard)) return false;
  const statement = body.slice(guard.length);
  const call = statement.startsWith('{') && statement.endsWith('}') ? statement.slice(1, -1) : statement;
  return /^Networking\.CreateLobby\(newSandbox\.Network\.LobbyConfig(?:\(\))?\{DestroyWhenHostLeaves=true,?\}\);$/.test(call);
}
