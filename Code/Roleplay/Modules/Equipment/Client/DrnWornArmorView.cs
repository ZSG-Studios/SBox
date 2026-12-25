#if !SERVER
namespace DarkRPNext.Client;

/// <summary>
/// Client: puts the worn vest on every player's body. All player bodies share the human skeleton, so one bone-merged model
/// per level fits them all; a custom player model with other proportions shows no vest (its armor still counts).
/// The vest carries the clothing tag, so corpses and the character preview copy it and a re-dress clears it (it is put back
/// here the same frame); firstperson-hidden keeps it out of your own view and out of clothing tints.
/// </summary>
internal sealed class DrnWornArmorView : GameObjectSystem<DrnWornArmorView>
{
	/// <summary>How far a body's bones may sit from the human ones, in units, before the vest would hang wrong.</summary>
	private const float BoneTolerance = 2f;
	private static readonly string[] fitBones = { "pelvis", "spine_0", "spine_1", "spine_2", "clavicle_L", "clavicle_R" };

	private readonly Dictionary<SkinnedModelRenderer, Worn> worn = new();
	private readonly HashSet<SkinnedModelRenderer> seen = new();

	private sealed class Worn
	{
		internal SkinnedModelRenderer Vest;
		internal Model Body;
		internal string Path;
		internal bool Fits;
		internal readonly HashSet<GameObject> Hidden = new();
	}

	public DrnWornArmorView( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) return;
		Listen( Stage.FinishUpdate, 40, Dress, "DarkRP worn armor" );
	}

	private void Dress()
	{
		if ( Scene.IsEditor || !ReferenceEquals( Scene, Game.ActiveScene ) ) return;
		if ( DrnDevSession.Active ) GameManager.Current?.DevWornArmor();
		seen.Clear();
		foreach ( var pawn in Scene.GetAllComponents<Player>() )
		{
			var body = pawn.Controller.IsValid() ? pawn.Controller.Renderer : null;
			if ( !body.IsValid() || !body.Model.IsValid() || !pawn.PlayerData.IsValid() ) continue;
			var look = DrnWornArmor.Look( pawn.PlayerData.WornArmor );
			if ( look == 0 ) continue;
			seen.Add( body );
			Wear( body, look );
		}
		if ( worn.Count == 0 ) return;
		foreach ( var (body, entry) in worn.ToArray() )
			if ( !seen.Contains( body ) ) { TakeOff( entry ); worn.Remove( body ); }
	}

	private void Wear( SkinnedModelRenderer body, int look )
	{
		if ( !worn.TryGetValue( body, out var entry ) ) worn[body] = entry = new Worn();
		var cut = DrnWornArmor.ShirtCut;
		foreach ( var child in body.GameObject.Children )
		{
			if ( !child.Tags.Has( "clothing" ) || entry.Vest.IsValid() && child == entry.Vest.GameObject ) continue;
			if ( !child.Enabled ) continue;
			var garment = child.GetComponent<SkinnedModelRenderer>()?.Model?.Name;
			cut = Math.Max( cut, DrnWornArmor.Cut( garment ) );
			if ( entry.Vest.IsValid() && DrnWornArmor.Replaced( garment ) ) { child.Enabled = false; entry.Hidden.Add( child ); }
		}

		var path = DrnWornArmor.ModelPath( look, cut );
		if ( entry.Body == body.Model && entry.Path == path && (entry.Vest.IsValid() || !entry.Fits) ) return;
		if ( entry.Vest.IsValid() ) entry.Vest.GameObject.Destroy();
		entry.Vest = null;
		entry.Body = body.Model;
		entry.Path = path;
		var model = Model.Load( path );
		entry.Fits = model.IsValid() && !model.IsError && Fits( body.Model, model );
		if ( !entry.Fits ) { Restore( entry ); return; }

		using var scope = Scene.Push();
		var go = new GameObject( false, "Worn armor" );
		go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		go.NetworkMode = NetworkMode.Never;
		go.Parent = body.GameObject;
		go.Tags.Add( "clothing" );
		go.Tags.Add( "firstperson-hidden" );
		entry.Vest = go.Components.Create<SkinnedModelRenderer>();
		entry.Vest.Model = model;
		entry.Vest.BoneMergeTarget = body;
		go.Enabled = true;
	}

	/// <summary>True when the body has the human torso bones in the human places.</summary>
	internal static bool Fits( Model body, Model vest )
	{
		foreach ( var name in fitBones )
		{
			var ours = vest.Bones.GetBone( name );
			var theirs = body.Bones.GetBone( name );
			if ( ours is null || theirs is null
				|| ours.LocalTransform.Position.Distance( theirs.LocalTransform.Position ) > BoneTolerance ) return false;
		}
		return true;
	}

	private static void TakeOff( Worn entry )
	{
		if ( entry.Vest.IsValid() ) entry.Vest.GameObject.Destroy();
		entry.Vest = null;
		Restore( entry );
	}

	private static void Restore( Worn entry )
	{
		foreach ( var item in entry.Hidden ) if ( item.IsValid() ) item.Enabled = true;
		entry.Hidden.Clear();
	}
}
#endif
