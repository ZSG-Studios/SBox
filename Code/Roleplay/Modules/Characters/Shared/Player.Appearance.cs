using DarkRPNext;

public sealed partial class Player
{
	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void RequestAppearance( int preset )
	{
#if SERVER
		GameManager.Current?.ApplyAppearance( Rpc.Caller, this, preset );
#endif
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void RequestAppearanceLocalized( int preset, bool french )
	{
#if SERVER
		GameManager.Current?.ApplyAppearance( Rpc.Caller, this, preset, french );
#endif
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void RequestReviewedAppearance( int preset, int expectedWorn, bool french )
	{
#if SERVER
		GameManager.Current?.ApplyReviewedAppearance( Rpc.Caller, this, preset, expectedWorn, french );
#endif
	}

	internal void RequestReviewedAppearance( int preset, int expectedWorn, bool french, Guid request )
	{
#if !SERVER
		if ( Appearance.Valid( preset ) && Appearance.Valid( expectedWorn )
			&& GameManager.Current?.BeginReviewedAppearance( this, request ) == true )
			RequestReviewedAppearanceResult( preset, expectedWorn, french, request );
#endif
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	private void RequestReviewedAppearanceResult( int preset, int expectedWorn, bool french, Guid request )
	{
#if SERVER
		GameManager.Current?.ApplyReviewedAppearance( Rpc.Caller, this, preset, expectedWorn, french, request );
#endif
	}

#if !SERVER
	private readonly Dictionary<SkinnedModelRenderer, (Color Original, Color Applied)> clothingTints = new();
	// The component showing a private tint preview, typed loosely so the retired editor can go (any
	// active owner works; the preview is local only and never sent).
	private Component tintEditor;
	private int previewPreset;
	private int previewBase;

	internal bool HasTintPreview( Component editor ) =>
		ReferenceEquals( tintEditor, editor ) && editor.IsValid() && editor.Active
		&& PlayerData.ClothingPreset == previewBase && Controller.IsValid()
		&& Controller.Renderer.IsValid() && SameWardrobe( Controller.Renderer );

	internal bool HasTintableClothing() => Controller.IsValid() && Controller.Renderer.IsValid()
		&& Controller.Renderer.GameObject.Children.Any( child => ClothingItem( child, Controller.Renderer ).IsValid() );

	// A favorite can be cleared without any preview. Track the outfit independently of tint changes.
	internal Func<bool> CaptureTintWardrobe()
	{
		var body = Controller.Renderer;
		var items = new HashSet<SkinnedModelRenderer>();
		foreach ( var child in body.GameObject.Children )
		{
			var item = ClothingItem( child, body );
			if ( item.IsValid() ) items.Add( item );
		}
		return () =>
		{
			if ( !Controller.IsValid() || !body.IsValid() || Controller.Renderer != body || items.Count == 0 ) return false;
			int count = 0;
			foreach ( var child in body.GameObject.Children )
			{
				var item = ClothingItem( child, body );
				if ( !item.IsValid() ) continue;
				if ( !items.Contains( item ) ) return false;
				count++;
			}
			return count == items.Count;
		};
	}

	internal void PreviewTint( Component editor, int preset )
	{
		if ( !editor.IsValid() || !editor.Active || !Appearance.Valid( preset )
			|| !HasTintableClothing() ) return;
		tintEditor = editor;
		previewPreset = preset;
		previewBase = PlayerData.ClothingPreset;
		RenderClothing( true );
	}

	internal void EndTintPreview( Component editor )
	{
		if ( !ReferenceEquals( tintEditor, editor ) ) return;
		tintEditor = null;
		RenderClothing();
	}

	protected override void OnPreRender() => RenderClothing();

	private void RenderClothing( bool starting = false )
	{
		var data = PlayerData;
		var preset = data.IsValid() && data.Scene == Scene && Game.ActiveScene == Scene && !Scene.IsDestroyed
			&& Network.Owner is { IsActive: true } owner && ReferenceEquals( data.Network.Owner, owner )
			&& ReferenceEquals( Connection.Find( owner.Id ), owner )
			? data.ClothingPreset : Appearance.Original;
		var body = Controller.IsValid() ? Controller.Renderer : null;
		if ( tintEditor is not null )
		{
			if ( tintEditor.IsValid() && tintEditor.Active && preset == previewBase
				&& body.IsValid() && (starting || SameWardrobe( body )) )
				preset = previewPreset;
			else tintEditor = null;
		}
		// Original can be a private preview too. Retain its item map until Apply or dismissal.
		if ( !body.IsValid() || !Appearance.Valid( preset ) || (preset == Appearance.Original && tintEditor is null) )
		{
			foreach ( var (item, entry) in clothingTints )
				if ( item.IsValid() && item.Tint == entry.Applied ) item.Tint = entry.Original;
			clothingTints.Clear();
			return;
		}

		foreach ( var (item, entry) in clothingTints )
		{
			if ( item.IsValid() && item.GameObject.Parent == body.GameObject && ClothingItem( item.GameObject, body ) == item ) continue;
			if ( item.IsValid() && item.Tint == entry.Applied ) item.Tint = entry.Original;
			clothingTints.Remove( item );
		}

		// Dresser may finish after replication or replace individual items on this same pawn.
		var swatch = Appearance.Swatch( preset );
		foreach ( var child in body.GameObject.Children )
		{
			var item = ClothingItem( child, body );
			if ( !item.IsValid() ) continue;
			var original = clothingTints.TryGetValue( item, out var prior ) && item.Tint == prior.Applied
				? prior.Original : item.Tint;
			var tint = original * swatch;
			if ( item.Tint != tint ) item.Tint = tint;
			clothingTints[item] = (original, tint);
		}
	}

	// Discard a local choice if the dresser replaced an item or rewrote its color.
	private bool SameWardrobe( SkinnedModelRenderer body )
	{
		var count = 0;
		foreach ( var child in body.GameObject.Children )
		{
			var item = ClothingItem( child, body );
			if ( !item.IsValid() ) continue;
			if ( !clothingTints.TryGetValue( item, out var entry ) || entry.Applied != item.Tint ) return false;
			count++;
		}
		return count > 0 && count == clothingTints.Count;
	}

	private static SkinnedModelRenderer ClothingItem( GameObject child, SkinnedModelRenderer body )
	{
		if ( !Wearable( child ) ) return null;
		var item = child.GetComponent<SkinnedModelRenderer>();
		return item != body ? item : null;
	}

	private static bool Wearable( GameObject child ) =>
		child.Tags.Has( "clothing" ) && !child.Tags.Has( "firstperson-hidden" );
#endif
}
