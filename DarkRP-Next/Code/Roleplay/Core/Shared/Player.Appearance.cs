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
#else
		DevReviewedAppearance( Rpc.Caller, preset, expectedWorn, request );
#endif
	}

#if !SERVER
	partial void DevReviewedAppearance( Connection caller, int preset, int expectedWorn, Guid request );
#endif
}
