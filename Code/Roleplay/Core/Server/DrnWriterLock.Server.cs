using System;
using System.Text;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// One writer per installation (H1-08). Before its first durable write, a dedicated server claims <see cref="Path"/> in the
/// data folder by writing its instance id and the time, and renews it every <see cref="BeatSeconds"/>. A second server
/// sharing the same data folder sees a fresh heartbeat (younger than <see cref="StaleSeconds"/>) under another id and
/// refuses every journal and revision write with <see cref="Refusal"/>, so money and items are never written by two
/// processes. A crashed or stopped server's claim goes stale on its own; nothing has to be deleted by hand. A refused server looks again once
/// a second and takes the claim over once it is stale, so a quick restart costs at most <see cref="StaleSeconds"/> of refused
/// writes, never an outage. If the owner stalls past
/// the stale time and another server takes over, the first one notices the foreign id at its next beat and stops writing.
/// Not an OS lock: two servers starting within the same instant could both claim; the later beat then stops one of them.
/// </summary>
internal static class DrnWriterLock
{
	internal const string Path = "drn_writer.lock";
	internal const double BeatSeconds = 5;
	internal const double StaleSeconds = 20;
	internal const string Refusal = "Another DarkRP Next server is using this data folder. Stop it, then restart this one.";

	private static readonly Guid instance = Guid.NewGuid();
	private static bool held;
	private static bool refused;
	private static double nextBeat;
	private static double nextRetry;

	internal static bool Refused => refused;

	private static int claims;
	/// <summary>A number for the current unbroken claim, 0 while none is held. Anything remembered about the data folder
	/// is good only while this stays the same: a claim lost and taken again means another server may have written.</summary>
	internal static int Tenure => held ? claims : 0;

	/// <summary>Refuse every later write with <paramref name="reason"/> (the save-format guard failed, H1-09).</summary>
	internal static void Block( string reason )
	{
		blocked = reason ?? Refusal;
		held = false;
		Log.Error( $"Writes refused: {blocked}" );
	}

	private static string blocked;

	/// <summary>True when this process holds the claim (taking it now if free). False, and logged once, when another server's
	/// claim is fresh. Off a dedicated host it always holds (the editor dev session writes nothing durable through this).</summary>
	internal static bool TryHold( out string refusal )
	{
		refusal = null;
		if ( blocked is not null ) { refusal = blocked; return false; }
		if ( !Application.IsDedicatedServer ) return true;
		if ( held ) return true;
		// While refused, look again at most once a second: the other claim may have gone stale (a quick restart).
		if ( refused && RealTime.NowDouble < nextRetry ) { refusal = Refusal; return false; }
		nextRetry = RealTime.NowDouble + 1;
		var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		if ( TryReadClaim( out var owner, out var at ) && owner != instance && now - at < StaleSeconds * 1000 && now >= at )
		{
			Refuse( owner );
			refusal = Refusal;
			return false;
		}
		Write( now );
		if ( !TryReadClaim( out owner, out _ ) || owner != instance )
		{
			Refuse( owner );
			refusal = Refusal;
			return false;
		}
		held = true;
		claims++;
		nextBeat = RealTime.NowDouble + BeatSeconds;
		Log.Info( refused
			? $"The other server's claim went stale; data folder claimed by this server ({instance:N}). Writes resume."
			: $"Data folder claimed by this server ({instance:N})." );
		refused = false;
		return true;
	}

	/// <summary>Renew the claim; call every server tick. Stops writing if another server took the claim over.</summary>
	internal static void Advance()
	{
		if ( !Application.IsDedicatedServer || blocked is not null ) return;
		if ( !held ) { TryHold( out _ ); return; }
		if ( RealTime.NowDouble < nextBeat ) return;
		nextBeat = RealTime.NowDouble + BeatSeconds;
		if ( TryReadClaim( out var owner, out _ ) && owner != instance )
		{
			held = false;
			Refuse( owner );
			return;
		}
		try { Write( DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() ); }
		catch ( Exception e ) { Log.Warning( $"Data folder claim not renewed: {e.Message}" ); }
	}

	/// <summary>Give the claim up once the last save of a stopping server or ending map is written, so the next server need
	/// not wait <see cref="StaleSeconds"/>. A later write by this server simply claims again; a crash still goes stale.</summary>
	internal static void Release()
	{
		if ( !held || !Application.IsDedicatedServer ) return;
		held = false;
		if ( !TryReadClaim( out var owner, out _ ) || owner != instance ) return;
		try { Write( 0 ); }
		catch ( Exception e ) { Log.Warning( $"Data folder claim not released: {e.Message}" ); }
	}

	private static void Refuse( Guid owner )
	{
		if ( refused ) return;
		refused = true;
		Log.Error( $"{Refusal} (claim {owner:N} in {Path}; this server is {instance:N}). Payments, purchases and saves are refused until that claim is {StaleSeconds} s old." );
	}

	private static void Write( long unixMs ) =>
		FileSystem.Data.WriteAllText( Path, $"{instance:N}|{unixMs}" );

	private static bool TryReadClaim( out Guid owner, out long unixMs )
	{
		owner = Guid.Empty;
		unixMs = 0;
		try
		{
			if ( !FileSystem.Data.FileExists( Path ) ) return false;
			var parts = FileSystem.Data.ReadAllText( Path )?.Trim().Split( '|' );
			return parts is { Length: 2 } && Guid.TryParse( parts[0], out owner ) && long.TryParse( parts[1], out unixMs );
		}
		catch ( Exception ) { return false; }
	}
}
