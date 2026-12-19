using Sandbox;

namespace DarkRPNext;

internal sealed partial class BuildingModels
{
	/// <summary>Preflight for a player-owned procedural block. Reserves nothing.
	/// Validate the staged root before publication and again at settlement.</summary>
	internal static bool TryPrepareProcedural( Player player, Connection owner, BuilderShapeKey key,
		string pieceId, Transform transform, out Func<List<GameObject>, bool> validate )
	{
		validate = null;
		if ( owner is null ) return false;
		var session = owner.Id;
		var account = (long)owner.SteamId;
		if ( !TryPrepareBuilder( player, out var hierarchy ) || player.Network.Owner != owner
			|| !ValidPlacement( transform ) || !CanonicalShape( key, pieceId ) ) return false;

		var scene = player.Scene;
		var limits = LimitsSystem.Get( scene );
		bool Current() => Host && Game.ActiveScene == scene && scene.IsValid() && !scene.IsDestroyed
			&& PropProtection.Active( owner ) && owner.Id == session && (long)owner.SteamId == account
			&& player.IsValid() && player.Network.Owner == owner && Player.FindForConnection( owner ) == player && LimitsSystem.Get( scene ) == limits
			&& BuildPermission.CanBuild( owner );

		if ( limits is null || !Current() ) return false;
		validate = roots =>
		{
			if ( !hierarchy( roots ) || !Current() ) return false;
			var root = roots[0];
			var block = root.GetComponent<BuilderProp>( true );
			return root.Children.Count == 0 && root.Components.GetAll().OfType<BuilderProp>().Count() == 1
				&& root.GetComponent<Ownable>( true )?.Owner == owner
				&& block.IsValid() && block.PieceId == pieceId && block.BuiltKey == key
				&& block.TryGetKey( out var live ) && live == key
				&& BuilderModelCache.TryGet( key, out var model ) && model.IsValid() && !model.IsError
				&& block.Renderer.IsValid() && block.Renderer.GameObject == root && block.Renderer.Model == model
				&& block.Collider.IsValid() && block.Collider.GameObject == root && block.Collider.Model == model
				&& ValidPlacement( root.WorldTransform ) && Current() && hierarchy( roots );
		};
		return true;
	}

	private static bool CanonicalShape( BuilderShapeKey key, string pieceId )
	{
		if ( pieceId is not null )
			return BuilderCatalog.Find( pieceId ) is { } piece && BuilderShapeKey.For( piece ) == key;

		// ConfigureBlock serializes custom parameters. Require exactly the key the block will rebuild.
		return key.Fit && BuilderShapeKey.TryCustom( key.Shape, key.Size, BuilderShapes.Format( key ), out var parsed )
			&& parsed == key;
	}

	internal static bool ValidPlacement( Transform transform )
	{
		var p = transform.Position;
		var s = transform.Scale;
		var r = transform.Rotation;
		var lengthSquared = r.x * r.x + r.y * r.y + r.z * r.z + r.w * r.w;
		return float.IsFinite( p.x ) && float.IsFinite( p.y ) && float.IsFinite( p.z )
			&& float.IsFinite( s.x ) && float.IsFinite( s.y ) && float.IsFinite( s.z )
			&& s.x > 0 && s.y > 0 && s.z > 0
			&& float.IsFinite( lengthSquared ) && lengthSquared > 0.25f;
	}
}
