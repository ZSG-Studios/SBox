using DarkRPNext;

// The car lot display (R-32), built the same way on the host (GameManager.StoreLot.Server.cs) and in the editor dev
// session (rp_dev_store car). A display car is a copy of a vehicle prefab's looks only: its model renderers and static
// colliders, under one fixture object. The prefab's drivetrain, seats, rigidbody and scripts are never enabled, so a
// display car can't be driven, entered, pushed or picked up with the physgun (drn_fixture). Bollards are Assets'
// lot_bollard along the street edge. Positions come from DrnStoreLot in lot space, placed by the lot's anchor.
public sealed partial class GameManager
{
	private const string StoreLotBollardModel = "models/drn/store/lot_bollard.vmdl";
	// Fixture tag for Safeguard when mounted.
	private const string StoreLotFixtureTag = "drn_fixture";

	/// <summary>On display cars, so Downtown's lighting finds them.</summary>
	internal const string StoreLotCarTag = "drn_lot_car";

	/// <summary>A pose in lot space (x toward the street, y to the left) placed at the lot anchor; facing the street.</summary>
	private static Transform StoreLotPose( Vector3 centre, float yaw, (float X, float Y) local )
	{
		var rotation = Rotation.FromYaw( yaw );
		return new Transform( centre + rotation * new Vector3( local.X, local.Y, 0f ), rotation );
	}

	/// <summary>A disabled, not-networked display copy of <paramref name="model"/>'s prefab at <paramref name="pose"/>; null if it has nothing to show.</summary>
	private static GameObject BuildStoreLotCar( Scene scene, string name, OwnedVehicleModel model, Transform pose )
	{
		if ( scene is null || model is null || ResourceLibrary.Get<PrefabFile>( model.Prefab ) is not { } prefab ) return null;
		GameObject source = null;
		GameObject display = null;
		try
		{
			source = GameObject.Clone( prefab, new CloneConfig { Transform = pose, StartEnabled = false } );
			if ( !source.IsValid() ) return null;
			display = scene.CreateObject( false );
			display.Name = name;
			display.Tags.Add( StoreLotFixtureTag );
			display.Tags.Add( StoreLotCarTag );
			display.Flags |= GameObjectFlags.NotSaved;
			display.WorldTransform = pose;
			var parts = 0;
			foreach ( var renderer in source.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
			{
				if ( renderer.Model is not { IsError: false } part ) continue;
				var child = scene.CreateObject( false );
				child.Name = renderer.GameObject.Name;
				child.Tags.Add( StoreLotFixtureTag );
				child.Flags |= GameObjectFlags.NotSaved;
				child.SetParent( display, false );
				child.WorldTransform = renderer.GameObject.WorldTransform;
				var copy = child.Components.Create<ModelRenderer>();
				copy.Model = part;
				copy.Tint = renderer.Tint;
				copy.MaterialGroup = renderer.MaterialGroup;
				copy.MaterialOverride = renderer.MaterialOverride;
				child.Components.Create<ModelCollider>().Model = part;
				child.Enabled = true;
				parts++;
			}
			if ( parts == 0 )
			{
				display.Destroy();
				return null;
			}
			return display;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] display car {model.Id} not built: {error.Message}" );
			if ( display.IsValid() ) display.Destroy();
			return null;
		}
		finally
		{
			if ( source.IsValid() ) source.Destroy();
		}
	}

	/// <summary>A disabled, not-networked object holding the lot's bollards; null when the model is missing.</summary>
	private static GameObject BuildStoreLotBollards( Scene scene, string name, Vector3 centre, float yaw, int bays )
	{
		var model = Model.Load( StoreLotBollardModel );
		if ( scene is null || model is null || model.IsError ) return null;
		var root = scene.CreateObject( false );
		root.Name = name;
		root.Tags.Add( StoreLotFixtureTag );
		root.Flags |= GameObjectFlags.NotSaved;
		root.WorldTransform = StoreLotPose( centre, yaw, (0f, 0f) );
		foreach ( var spot in DrnStoreLot.Bollards( bays ) )
		{
			var post = scene.CreateObject( false );
			post.Name = "bollard";
			post.Tags.Add( StoreLotFixtureTag );
			post.Flags |= GameObjectFlags.NotSaved;
			post.SetParent( root, false );
			post.WorldTransform = StoreLotPose( centre, yaw, spot );
			post.Components.Create<ModelRenderer>().Model = model;
			post.Components.Create<ModelCollider>().Model = model;
			post.Enabled = true;
		}
		return root;
	}
}
