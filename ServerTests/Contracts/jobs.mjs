// Match the current direct C# paths. Keep command and reserved IDs, mask log text.
function compact(source) {
  return source.replace(/\/\/[^\n]*|\/\*[\s\S]*?\*\/|"""+[\s\S]*?"""+|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"/g,
    token => token.startsWith('/') ? '' :
      /^"(rp_jobs_refresh|drn\.citizen|drn\.courier)"$/.test(token) ? token : '""')
    .replace(/\s+/g, '');
}

export function jobContracts(sources) {
  const code = new Map(sources.map(([path, text]) => [path, compact(text)]));
  const startup = code.get('Code/Roleplay/Core/Server/JobCatalogStartup.Server.cs') ?? '';
  const catalog = code.get('Code/Roleplay/Extensions/AddonJobCatalog.cs') ?? '';
  const all = [...code.values()].join('\n');

  const dedicated = startup.includes('classJobCatalogStartup:GameObjectSystem<JobCatalogStartup>,ISceneStartup{')
    && /voidISceneStartup\.OnHostInitialize\(\)\{if\(Application\.IsDedicatedServer&&!Game\.IsOnMenu\)(?:Refresh\(\);|\{Refresh\(\);\})\}/.test(startup);
  const host = /\[ConCmd\("rp_jobs_refresh",ConVarFlags\.Server\|ConVarFlags\.Admin(?:,Help="")?\)\]publicstaticvoidRefreshCommand\(Connectioncaller\)\{if\(Application\.IsDedicatedServer&&caller\?\.IsHost==true\)(?:Refresh\(\);|\{Refresh\(\);\})\}/.test(startup)
    && all.split('"rp_jobs_refresh"').length === 2;
  const dispatch = startup.includes(compact(`
    private static void Refresh() {
      if (!AddonJobCatalog.TryRefresh(out var error)) {
        Log.Warning($"");
        return;
      }`))
    && startup.match(/Refresh\(/g)?.length === 4 // two calls, private declaration, TryRefresh
    && all.match(/AddonJobCatalog\.TryRefresh\(/g)?.length === 1;

  const retention = catalog.includes(compact(`
    public static IReadOnlyList<AddonJob> Current { get; private set; } = Array.Empty<AddonJob>();`))
    && catalog.includes(compact(`
      public static bool TryRefresh(out string error) {
        try {
          if (!TryDiscover(new[] { "drn.citizen", "drn.courier" }, out var candidate, out error))
            return false;
          #if SERVER
          if (!JobCatalogStartup.TryApprove(candidate, out error)) return false;
          #endif
          Current = candidate;
          return true;
        }
        catch (Exception) {
          error = "";
          return false;
        }
      }`))
    && catalog.match(/Current=/g)?.length === 1;
  return { dedicated, host, dispatch, retention };
}
