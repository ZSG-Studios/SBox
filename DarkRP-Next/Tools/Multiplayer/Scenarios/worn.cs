// Client: what this client draws on another player: the replicated number and the vest it put on their body.
// @SIDE@ is 'front', 'back' (stand about 2.5 m from them on that side first, for the screenshot) or 'none'.
var me = Player.FindLocalPlayer();
var found = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value == long.Parse( "@ACCOUNT@" ) );
var corpses = Game.ActiveScene.GetAllObjects( true ).Count( o => o.Name == "Ragdoll" && o.Children.Any( c => c.Name == "Worn armor" ) );
if ( found is null || !found.Controller.IsValid() || !found.Controller.Renderer.IsValid() ) return $"no player corpses={corpses}";
var body = found.Controller.Renderer;
if ( "@SIDE@" != "none" && me is not null )
{
	var way = found.Controller.EyeAngles.ToRotation().Forward.WithZ( 0 ).Normal * ("@SIDE@" == "back" ? -100f : 100f);
	me.WorldPosition = found.WorldPosition + way;
	me.Controller.EyeAngles = Rotation.LookAt( -way ).Angles();
}
await Task.Delay( 700 );
var vests = body.GameObject.Children.Where( c => c.Name == "Worn armor" && c.Enabled ).ToList();
var drawn = vests.FirstOrDefault()?.GetComponent<SkinnedModelRenderer>();
var ok = drawn.IsValid() && drawn.Model.IsValid() && !drawn.Model.IsError && drawn.BoneMergeTarget == body;
return $"tier={DarkRPNext.DrnWornArmor.LevelOf( found )} packed={found.PlayerData.WornArmor} vests={vests.Count} drawn={ok} model={drawn?.Model?.Name ?? "none"} corpses={corpses}";
