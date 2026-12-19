using DarkRPNext;

// Editor dev session for R-35 (see DrnDevSession): the dev job "dev.medic" requires the sky blue uniform (preset 1),
// matching its job detail; every other dev job is free. Joining Medic on the Jobs page (rp job dev.medic) shows the lock.
// Never compiled with SERVER and inert unless DrnDevSession.Active.
public sealed partial class GameManager
{
#if !SERVER
	private double devUniformRequiredNext;

	partial void DevUniformRequired( Connection caller, Guid request )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;
		var now = RealTime.NowDouble;
		var known = now >= devUniformRequiredNext;
		if ( known ) devUniformRequiredNext = now + UniformRequiredInterval;
		var required = known && dev.JobId == "dev.medic";
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveUniformRequired( Connection.Local.Id, request, known, required, required ? 1 : 0 );
	}
#endif
}
