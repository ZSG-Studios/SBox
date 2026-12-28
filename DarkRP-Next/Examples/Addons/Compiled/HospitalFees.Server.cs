using System.Collections.Generic;
using DarkRPNext;

namespace CityExamples;

/// <summary>
/// Medical example: read every hospital's current treatment fee and who serves it, for a directory or a noticeboard.
/// Fees are the owner's setting within the type's bounds (Docs/Configuration/Business.md); Medical charges them itself.
/// Host only: off the host the list is empty.
/// </summary>
internal static class HospitalFees
{
	internal static IReadOnlyList<string> Lines()
	{
		var lines = new List<string>();
		foreach ( var id in Businesses.OfType( "medical.hospital" ) )
		{
			var name = Businesses.Get( id )?.Name ?? id;
			var fee = Businesses.Fee( id, "treat" );
			var who = Businesses.Staffing( id ) switch
			{
				DrnBusinessStaffing.Staff => $"{Businesses.OnDutyCount( id )} on duty",
				DrnBusinessStaffing.Npc => "NPC doctor",
				_ => "closed",
			};
			lines.Add( fee is { } f ? $"{name}: treatment ${f} ({who})" : $"{name}: no treatment ({who})" );
		}

		return lines;
	}
}
