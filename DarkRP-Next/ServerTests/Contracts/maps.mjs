// Keep the source check portable. The companion C# test exercises the real
// selection and reload methods with a simulated scene and in-memory settings.
export function mapContracts(sources) {
  const files = new Map(sources.map(([path, text]) => [path, text
    .replace(/\/\/[^\n]*|\/\*[\s\S]*?\*\/|"""+[\s\S]*?"""+|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"/g,
      token => token.startsWith('/') ? '' : token === '""' ? '""' : '"text"')
    .replace(/\s+/g, '')]));
  const startup = files.get('Code/Roleplay/Core/Server/MapSettingsStartup.Server.cs') ?? '';
  const config = files.get('Code/Roleplay/Configuration/RpConfig.Server.cs') ?? '';
  const entry = 'voidISceneStartup.OnHostInitialize(){if(!Application.IsDedicatedServer||Game.IsOnMenu)return;';
  const loaded = 'privateMapInstanceLaunchMap(){MapInstanceselected=null;foreach(varmapinScene.GetAllComponents<MapInstance>()){'
    + 'if(!map.IsValid()||map.Scene!=Scene||!map.Active||!map.UseMapFromLaunch||!map.IsLoaded)continue;'
    + 'if(selectedisnotnull)returnnull;selected=map;}returnselected;}';
  const guard = 'if(latestStartup!=attempt)return;';
  const select = 'latestStartup=startup=newobject();boundMap=null;boundId=null;pending=true;selecting=false;'
    + 'deferred=Scene.IsLoading;if(deferred){RpConfig.DeferMapSelection();return;}AdvanceSelection();}'
    + 'internalvoidAdvanceSelection(){varattempt=startup;'
    + 'if(!pending||selecting||latestStartup!=attempt||!Application.IsDedicatedServer||Game.IsOnMenu||Scene.IsLoading)return;'
    + 'selecting=true;try{varmap=LaunchMap();varid=map?.MapName;' + guard
    + 'if(string.IsNullOrEmpty(id)){if(!deferred)RpConfig.DeferMapSelection();deferred=true;return;}'
    + 'pending=false;varselected=RpConfig.SelectMap(id);' + guard
    + 'varreplaced=Scene.IsLoading||!ReferenceEquals(map,LaunchMap())||map.MapName!=id;' + guard
    + 'if(replaced){RpConfig.DeferMapSelection();deferred=true;pending=true;return;}'
    + 'boundMap=map;boundId=id;if(!selected)Log.Warning("text");'
    + 'elseif(RpConfig.ValidatedSettingsForMap(id)isnotnull)Log.Info($"text");}'
    + 'finally{if(startup==attempt)selecting=false;}}';
  const ready = 'internalboolReadyForAdmission(){AdvanceSelection();varattempt=startup;'
    + 'returnattemptisnotnull&&latestStartup==attempt&&!pending&&!selecting'
    + '&&Application.IsDedicatedServer&&!Game.IsOnMenu&&!Scene.IsLoading'
    + '&&boundMapisnotnull&&ReferenceEquals(boundMap,LaunchMap())&&boundMap.MapName==boundId'
    + '&&latestStartup==attempt&&RpConfig.ValidatedSettingsForMap(boundId)isnotnull;}';
  return {
    dedicated: startup.includes('classMapSettingsStartup:GameObjectSystem<MapSettingsStartup>,ISceneStartup{')
      && startup.includes(entry),
    source: startup.includes(loaded) && startup.includes(select) && startup.includes(ready)
      && [...files.values()].join('\n').match(/RpConfig\.SelectMap\(/g)?.length === 1,
    invalidate: startup.includes(entry + select) && startup.includes(loaded)
      && config.includes('internalstaticvoidDeferMapSelection(){latestReload=newobject();latestReloadAccepted=false;Current=null;selectedMap="";awaitingMap=true;}')
      && config.includes('publicstaticboolSelectMap(stringmapId){if(string.IsNullOrEmpty(mapId)){DeferMapSelection();returnfalse;}varnext=NormalizeMapId(mapId);awaitingMap=false;if(next!=selectedMap)Current=null;selectedMap=next;returnReload();}')
      && config.includes('if(string.IsNullOrEmpty(id)||id.Length>127)return"";')
      && config.includes('TryReadCandidate(boolpreview,outRpSettingscandidate){candidate=null;if(awaitingMap){if(preview)Log.Info("text");returnfalse;}varmap=selectedMap;')
      && config.includes('if(map=="")returnReject("text");')
      && config.indexOf('if(map=="")returnReject("text");') < config.indexOf('vardata=FileSystem.Data;')
      && config.includes('privatestaticboolReload(){if(awaitingMap)returnfalse;varattempt=newobject();latestReload=attempt;latestReloadAccepted=false;'
        + 'if(!TryReadCandidate(preview:false,outvarcandidate)||!ReferenceEquals(latestReload,attempt))returnfalse;'
        + 'if(ActiveMapSettingsis{}previous)candidate.InheritDiscardContinuity(previous);'
        + 'varlimit=GarageLimitPreview.Current();if(!ReferenceEquals(latestReload,attempt))returnfalse;vehicleLimitAtReload=limit;'
        + 'Current=candidate;latestReloadAccepted=true;')
      && config.includes('publicstaticboolEnsureLoaded()=>Currentisnotnull||Reload();')
  };
}
