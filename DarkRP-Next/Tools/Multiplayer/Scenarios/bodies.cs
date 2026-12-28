// Client: what this client draws of a player. @WHO@ an account, @VIEW@: own (the camera behind this player), down (first person, eyes
// down), first (back to normal) or other (stand 2.5 m in front of @WHO@ and look at them). Answers the body and what they hold.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var me = Player.FindLocalPlayer(); if ( me is null ) return "ERR no player";
var seen = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value.ToString() == "@WHO@" );
if ( seen is null || !seen.Controller.IsValid() || !seen.Controller.Renderer.IsValid() ) return "ERR no body";
var view = "@VIEW@";
var level = me.Controller.EyeAngles;
if ( view == "own" ) { me.Controller.ThirdPerson = true; me.Controller.EyeAngles = new Angles( 8, level.yaw, 0 ); }
if ( view == "down" ) { me.Controller.ThirdPerson = false; me.Controller.EyeAngles = new Angles( 75, level.yaw, 0 ); }
if ( view == "first" ) { me.Controller.ThirdPerson = false; me.Controller.EyeAngles = new Angles( 0, level.yaw, 0 ); }
if ( view == "other" )
{
	var way = seen.Controller.EyeAngles.ToRotation().Forward.WithZ( 0 ).Normal;
	me.WorldPosition = seen.WorldPosition + way * 100f;
	me.Controller.EyeAngles = new Angles( 10, Rotation.LookAt( -way ).Yaw(), 0 );
}
await Task.Delay( 1500 );
var body = seen.Controller.Renderer;
var worn = body.GameObject.Children.SelectMany( c => c.GetComponents<SkinnedModelRenderer>( true ) ).Where( r => r.BoneMergeTarget == body ).ToList();
var all = seen.GameObject.GetComponentsInChildren<ModelRenderer>( true ).Where( r => r.Enabled ).ToList();
var bad = all.Where( r => !r.Model.IsValid() || r.Model.IsError ).Select( r => r.GameObject.Name ).ToList();
var held = seen.GetComponent<PlayerInventory>()?.ActiveWeapon;
var gun = held.IsValid() ? string.Join( ",", all.Where( r => r.GameObject.IsDescendant( held.GameObject ) || r.GetComponentInParent<BaseWeaponModel>() is not null ).Select( r => r.Model?.ResourceName ).Distinct() ) : "none";
return $"body={body.Model?.ResourceName ?? "none"} shown={body.Enabled && body.GameObject.Enabled} clothes={worn.Count} renderers={all.Count} errors={bad.Count}[{string.Join( ",", bad )}] holds={held?.GetType().Name ?? "nothing"} gun={gun} third={me.Controller.ThirdPerson}";
