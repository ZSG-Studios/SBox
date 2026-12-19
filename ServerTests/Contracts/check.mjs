import { mapContracts } from './maps.mjs';
import { jobContracts } from './jobs.mjs';
import { dedicatedLobby } from './hosting.mjs';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../../', import.meta.url));
const read = path => readFileSync(join(root, path), 'utf8').replace(/^\uFEFF/, '');
const project = JSON.parse(read('darkrp_next.sbproj'));
const meta = project.Metadata;
const net = JSON.parse(read('ProjectSettings/Networking.config'));
let failures = 0;
function check(ok, label) {
  console.log(ok ? 'PASS' : 'FAIL', label);
  if (!ok) failures++;
}

check(project.Type === 'game' && project.Org === 'local' && project.Ident === 'darkrp_next'
  && project.Title === 'DarkRP Next' && project.IncludeSourceFiles === false, 'local game identity and source exclusion');
check([meta.StartupScene, meta.SystemScene].every(scene => scene?.endsWith('.scene')
  && existsSync(join(root, 'Assets', scene))) && meta.MapSettings?.NeedsMap === true
  && meta.MapList?.length > 0, 'scene files and map selection');
check(meta.LaunchMode === 'DedicatedServerOnly' && meta.GameNetworkType === 'Multiplayer'
  && Number.isInteger(meta.MaxPlayers) && meta.MaxPlayers >= 2, 'dedicated multiplayer');
check(net.DestroyLobbyWhenHostLeaves === true && net.AutoSwitchToBestHost === false
  && net.ClientsCanSpawnObjects === false && net.ClientsCanRefreshObjects === false,
  'migration and client object creation disabled');

function* sources(dir) {
  for (const entry of readdirSync(join(root, dir), { withFileTypes: true })) {
    const path = dir + '/' + entry.name;
    if (entry.isDirectory()) {
      if (!['obj', 'bin'].includes(entry.name)) yield* sources(path);
    } else if (/\.(cs|razor)$/i.test(path)) yield path;
  }
}

// Match the current C# conventions. This is a source smoke test, not a parser.
const raw = [...sources('Code')].map(path => [path, read(path)]);
check(dedicatedLobby(raw), 'single SERVER lobby creation guarded by dedicated runtime and inactive networking, destroy on host exit');
const maps = mapContracts(raw);
check(maps.dedicated, 'server-only map startup requires dedicated non-menu host initialization');
check(maps.source, 'select only the single loaded launch MapInstance.MapName including fallback');
check(maps.invalidate, 'missing, ambiguous or changed map clears stale settings before reload');
const jobs = jobContracts(raw);
check(jobs.dedicated, 'job startup requires dedicated host scene outside menu');
check(jobs.host, 'rp_jobs_refresh requires server/admin flags and dedicated host caller');
check(jobs.dispatch, 'only guarded startup and command reach private job refresh');
check(jobs.retention, 'job snapshot publishes only after successful discovery');
const files = raw.map(([path, source]) => [path, source
  .replace(/\/\*[\s\S]*?\*\/|\/\/[^\n]*/g, '').replace(/\s+/g, '')]);

const rp = files.filter(([path]) => path.startsWith('Code/Roleplay/'));
const reportRpc = new Map(rp).get('Code/Roleplay/Modules/Moderation/Shared/GameManager.Reports.cs') ?? '';
for (const dispatch of ['SubmitReport(Rpc.Caller,target,reason)', 'ReadReportPage(Rpc.Caller,page)', 'CloseReport(Rpc.Caller,id)', 'ChangeStaffQueueAlerts(Rpc.Caller,enabled,french)', 'ShowStaffQueueAlerts(Rpc.Caller,french)', 'ChangeClaimAnswerAlerts(Rpc.Caller,enabled,french)', 'ReadAwaitingClaimsPage(Rpc.Caller,page,french)', 'GiveReportGuidance(Rpc.Caller,id,topic,french)']) {
  check(reportRpc.includes('#ifSERVER' + dispatch + ';#endif'), 'report request uses host caller ' + dispatch);
}
check(reportRpc.includes('[Rpc.Broadcast(NetFlags.HostOnly)]privatevoidReceiveReportReply('),
  'private report reply originates on host');
const misplaced = rp.filter(([path, code]) => !path.endsWith('.Server.cs') &&
  (/\/Server\//i.test(path) || /FileSystem\.Data|class(RpConfig|RpSettings|Profiles|LocalStore|ProfileJournal|Rewards|Delivery|PropProtection|PropPolicy)\b|recordProfile\(/.test(code)));
check(rp.some(([p]) => p.endsWith('.Server.cs')) && !misplaced.length,
  'server implementation suffix ' + misplaced.map(([p]) => p).join(', '));

const server = rp.filter(([path]) => path.endsWith('.Server.cs')).map(([, code]) => code).join('\n');
const commands = rp.find(([path]) => path.endsWith('/Shared/GameManager.Commands.cs'))?.[1] ?? '';
check(commands.includes('[Rpc.Host]privatevoidRequestRoleplay(stringaction,Guidticket){#ifSERVERRunRoleplay(Rpc.Caller,action,ticket);#endif}'),
  'shared request dispatch uses server caller');
check(commands.includes('[Rpc.Broadcast(NetFlags.HostOnly)]privatevoidReceiveRoleplay(Guidrecipient,Guidticket,stringmessage){if(Connection.Local?.Id!=recipient)return;'),
  'feedback requires host sender and local recipient guard');
const calls = files.reduce((n, [, code]) => n + (code.match(/ReceiveRoleplay\(/g)?.length ?? 0), 0);
const ownerDelivery = [
  'varrecipient=owner.Id;varaccount=owner.SteamId.Value;varadmission=sessions[recipient];varroute=admission.Route;',
  'varticket=route.Ticket;boolSameAudience()=>owner.IsActive&&owner.Id==recipient&&owner.SteamId.Value==account',
  '&&ReferenceEquals(Connection.Find(recipient),owner)&&Connection.All.Contains(owner)',
  '&&ProfileReady(owner)&&ReferenceEquals(sessions[recipient],admission)&&ReferenceEquals(admission.Route,route)&&route.Ticket==ticket;',
  'using(Rpc.FilterInclude(owner)){if(!SameAudience()||!current()||!SameAudience())return;',
  'varmessage=render();if(messageisnull||!SameAudience())return;',
  'ReceiveRoleplay(recipient,ticket,ReplyStatus(owner)+message);}'
].join('');
check(calls === 2 && server.includes(ownerDelivery),
  'only feedback call is filtered to owner before transmission');
console.log(failures + ' failed');
process.exitCode = failures ? 1 : 0;




