using DarkRPNext;

// R-35 uniform lock on the host (Server APIs): RequiredUniform for the caller only, two requests a second.
public sealed partial class GameManager
{
	private readonly Dictionary<Guid, double> uniformRequiredNext = new();

	private void UniformRequiredOnHost( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || caller is null ) return;
		void Send( bool known, int? tint = null )
		{
			using ( Rpc.FilterInclude( caller ) ) ReceiveUniformRequired( caller.Id, request, known, tint is > 0, tint ?? 0 );
		}
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller ) || !caller.IsActive
			|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) || !RpConfig.EnsureLoaded() )
		{
			Send( false );
			return;
		}
		var now = RealTime.NowDouble;
		if ( uniformRequiredNext.TryGetValue( caller.Id, out var next ) && now < next )
		{
			Send( false );
			return;
		}
		if ( uniformRequiredNext.Count > 256 )
			foreach ( var stale in uniformRequiredNext.Where( x => x.Value <= now ).Select( x => x.Key ).ToArray() ) uniformRequiredNext.Remove( stale );
		uniformRequiredNext[caller.Id] = now + UniformRequiredInterval;
		Send( true, RequiredUniform( caller ) );
	}
}
