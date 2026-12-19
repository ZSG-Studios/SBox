#if !SERVER
namespace DarkRPNext;

// Editor dev session only: shows a building refusal exactly as a host refusal arrives (notice, Last, Received), so each
// reason's wording and the screens that react to it can be checked without a dedicated server. Grants or changes nothing.
public static partial class DrnBuildRefusals
{
	[ConCmd( "rp_dev_refusal", Help = "Editor dev session only: rp_dev_refusal <code 1-15> shows that building refusal as if the host sent it; 'all' shows each in turn." )]
	internal static void DevRefusal( string code )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_refusal works only in the editor dev session (rp_dev_session 1)." ); return; }
		if ( string.Equals( code, "all", StringComparison.OrdinalIgnoreCase ) ) { _ = DevAll(); return; }
		if ( !int.TryParse( code, out var value ) || !Known( (DrnBuildRefusal)value ) )
		{
			Log.Info( $"rp_dev_refusal: give a code from 1 to {(int)Highest}, or 'all'." );
			return;
		}
		DevShow( (DrnBuildRefusal)value );
	}

	private static async System.Threading.Tasks.Task DevAll()
	{
		for ( var i = 1; i <= (int)Highest; i++ )
		{
			if ( !DrnDevSession.Active ) return;
			DevShow( (DrnBuildRefusal)i );
			await GameTask.DelaySeconds( 1.5f );
		}
	}

	private static void DevShow( DrnBuildRefusal reason )
	{
		Last = reason;
		LastAt = RealTime.Now;
		Show( reason );
		Received?.Invoke( reason );
		Log.Info( $"rp_dev_refusal: {(int)reason} {reason}: {Text( reason )}" );
	}
}
#endif
