// Assets v2 editor check, part 1: load every new model, material and prefab; report errors, bounds, physics, components.
var log = new System.Text.StringBuilder();
object Prop( object o, string name ) { try { return o?.GetType().GetProperty( name )?.GetValue( o ); } catch ( Exception e ) { return "ERR " + e.Message; } }

var models = new[] {
	"models/drn/atm/atm.vmdl",
	"models/drn/store/counter.vmdl", "models/drn/store/shelf.vmdl", "models/drn/store/sign.vmdl",
	"models/drn/store/lot_sign.vmdl", "models/drn/store/lot_bollard.vmdl",
	"models/drn/vehicles/ambulance.vmdl", "models/drn/vehicles/service_van.vmdl",
	"vehicles/buggy/buggy_rigged.vmdl",
	"models/drn/comms/mailbox.vmdl", "models/drn/comms/bulletin_board.vmdl", "models/drn/cash/cash_bundle.vmdl",
	"models/drn/police/handcuffs.vmdl", "models/drn/police/baton.vmdl" };
log.AppendLine( "== models" );
foreach ( var p in models )
{
	try
	{
		var m = Model.Load( p );
		if ( m is null ) { log.AppendLine( $"{p}: NULL" ); continue; }
		var phys = Prop( m, "Physics" );
		log.AppendLine( $"{p}: error={m.IsError} bounds={m.Bounds.Mins}..{m.Bounds.Maxs} materials={Prop( m, "MaterialCount" )} physics={( phys is null ? "none" : Prop( Prop( phys, "Parts" ), "Count" ) )}" );
	}
	catch ( Exception e ) { log.AppendLine( $"{p}: {e.GetType().Name} {e.Message}" ); }
}

var mats = new[] {
	"models/drn/atm/atm.vmat", "models/drn/store/store.vmat", "models/drn/vehicles/vehicles.vmat", "models/drn/props/props.vmat",
	"materials/drn/window/frame.vmat", "materials/drn/window/glass.vmat", "materials/drn/window/interior.vmat",
	"materials/drn/window/glass_clear.vmat", "materials/drn/window/glass_smoked.vmat" };
log.AppendLine( "== materials" );
foreach ( var p in mats )
{
	try
	{
		var m = Material.Load( p );
		log.AppendLine( $"{p}: {( m is null ? "NULL" : $"loaded error={Prop( m, "IsError" )} shader={Prop( Prop( m, "Shader" ), "ResourcePath" )}" )}" );
	}
	catch ( Exception e ) { log.AppendLine( $"{p}: {e.GetType().Name} {e.Message}" ); }
}

var outfits = new[] { "clerk", "doctor", "paramedic", "mechanic", "teller", "greeter", "dispatcher", "resident", "nurse", "taxi_driver", "police_officer" };
log.AppendLine( "== npc prefabs (cloned into a scratch scene)" );
var scene = new Scene();
using ( scene.Push() )
{
	foreach ( var id in outfits )
	{
		var p = $"prefabs/drn/npc/outfit_{id}.prefab";
		try
		{
			var go = GameObject.Clone( p );
			if ( go is null ) { log.AppendLine( $"{id}: clone NULL" ); continue; }
			var npc = go.Components.Get<DarkRPNext.DrnBusinessNpc>();
			var dresser = go.Components.GetInDescendantsOrSelf<Dresser>();
			var outfitsComp = go.Components.Get<Sandbox.Npcs.NpcOutfits>();
			var smr = go.Components.GetInDescendantsOrSelf<SkinnedModelRenderer>();
			log.AppendLine( $"{id}: npc={( npc is null ? "MISSING" : $"Role={npc.Role} Yaw={npc.Yaw} renderer={( Prop( npc, "Renderer" ) is null ? "null" : "set" )}" )} tags={go.Tags} dresser={( dresser is null ? "MISSING" : $"{dresser.Clothing?.Count} items" )} outfits={outfitsComp?.Outfits?.Count}/{outfitsComp?.FacialAppearances?.Count} model={smr?.Model?.ResourcePath} components={go.Components.GetAll().Count()}" );
		}
		catch ( Exception e ) { log.AppendLine( $"{id}: {e.GetType().Name} {e.Message}" ); }
	}
	try
	{
		var buggy = GameObject.Clone( "vehicles/buggy/buggy.prefab" );
		var r = buggy?.Components.GetInDescendantsOrSelf<SkinnedModelRenderer>();
		log.AppendLine( $"== buggy.prefab: {( buggy is null ? "NULL" : $"model={r?.Model?.ResourcePath} error={r?.Model?.IsError} components={buggy.Components.GetAll().Count()}" )}" );
	}
	catch ( Exception e ) { log.AppendLine( $"buggy: {e.GetType().Name} {e.Message}" ); }
}
// Driveable variants (R-04): bones and their parents; wheel_*_spin must sit at the tyre centre (±70, ±41, 16) in model
// space, and each wheel mesh must render at its wheel (if wheels sit at the origin or twice offset, flip the mesh/bone space).
foreach ( var path in new[] { "models/drn/vehicles/ambulance_drive.vmdl", "models/drn/vehicles/service_van_drive.vmdl" } )
{
	var m = Model.Load( path );
	log.AppendLine( $"{path}: error={m.IsError} bones={m.Bones.AllBones.Count()} bounds={m.Bounds}" );
	foreach ( var bone in m.Bones.AllBones )
		log.AppendLine( $"  {bone.Name} parent={bone.Parent?.Name} local={bone.LocalTransform.Position} model={m.GetBoneTransform( bone.Index ).Position}" );
}
// Police weapons (R-49): prefabs clone, carry Government's components, and point at our models.
foreach ( var path in new[] { "weapons/police/handcuffs.prefab", "weapons/police/baton.prefab", "weapons/police/handcuffs_vm.prefab", "weapons/police/baton_vm.prefab", "weapons/police/handcuffs_wm.prefab", "weapons/police/baton_wm.prefab" } )
{
	try
	{
		using ( scene.Push() )
		{
			var go = GameObject.Clone( path );
			var types = string.Join( ",", go.Components.GetAll( FindMode.EverythingInSelfAndDescendants ).Select( c => c.GetType().Name ) );
			var models = string.Join( ",", go.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ).Select( r => r.Model?.ResourcePath ) );
			log.AppendLine( $"{path}: {types} | {models}" );
			go.Destroy();
		}
	}
	catch ( Exception e ) { log.AppendLine( $"{path}: {e.GetType().Name} {e.Message}" ); }
}
scene.Destroy();
return log.ToString();
