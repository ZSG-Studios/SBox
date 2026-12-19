using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

namespace Sandbox;

/// <summary>
/// Staff voice mutes (R-40) on Sandbox's voice component, from our side: a partial of upstream's empty
/// <c>public partial class SandboxVoice : Voice</c> (extension point agreed with Sandbox Core, Docs/Team/SandboxUpdate.md,
/// dcacef1). The host decides who is muted and sends the list to every client (<see cref="DrnStaffAdmin.IsVoiceMuted"/>).
/// Voice goes from speaker to listeners, so both ends drop it: a muted speaker sends to nobody, and every listener
/// refuses a muted speaker even if that speaker's client skips its own check. The player's own mutes still apply (base).
/// Also carries Communication's proximity voice range (<see cref="DrnCommsVoice"/>), since these are the only overrides.
/// </summary>
public partial class SandboxVoice
{
	protected override IEnumerable<Connection> ExcludeFilter()
	{
		if ( Connection.Local is { } me && DrnStaffAdmin.IsVoiceMuted( me.Id ) )
			return Connection.All.ToArray();
		// Proximity voice (Communication, 825d87d): skip players out of range; empty when the range is 0 (map-wide).
		return (base.ExcludeFilter() ?? Enumerable.Empty<Connection>()).Concat( DrnCommsVoice.OutOfRange() );
	}

	protected override bool ShouldHearVoice( Connection connection )
	{
		if ( connection is not null && DrnStaffAdmin.IsVoiceMuted( connection.Id ) ) return false;
		// Listener side of proximity voice: drop out-of-range voice even if the speaker skipped its own check.
		return base.ShouldHearVoice( connection ) && DrnCommsVoice.Hears( connection );
	}
}
