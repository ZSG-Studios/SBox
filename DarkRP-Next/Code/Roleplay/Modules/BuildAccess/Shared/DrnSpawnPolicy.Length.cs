namespace DarkRPNext;

// The limit for Sandbox's building pieces, which are sized in builder units. Models are checked by FitsProp.
public static partial class DrnSpawnPolicy
{
	/// <summary>A building piece that exists but is over MaxSide.</summary>
	internal static bool TooLongPiece( string id )
	{
		if ( BuilderCatalog.Find( id ) is null ) return false;
		var fits = true;
		LimitBuilder( id, ref fits );
		return !fits;
	}

	static partial void LimitBuilder( string id, ref bool fits )
	{
		var size = BuilderCatalog.Find( id ).Size * BuilderCatalog.Unit;
		fits = size.x <= MaxSide && size.y <= MaxSide && size.z <= MaxSide;
	}
}
