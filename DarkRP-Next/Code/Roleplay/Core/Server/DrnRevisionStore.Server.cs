#if SERVER
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DarkRPNext;

// Single host writer per root. Only the caller knows the authenticated account and payload codec.
// Two alternating, digest-checked slots: a write only replaces the older verified slot.
// While this server holds the writer lock nobody else changes these files, so each account's verified state is kept
// in memory: a save then opens one file (its own read-back) instead of about five. Any failure forgets it.
internal sealed class DrnRevisionStore( string root, string magic, string extension )
{
	private const int MaxChars = 4096;
	private const int MaxBytes = MaxChars * 3 + 128;
	private int busy;
	private bool tornLogged;
	private readonly Dictionary<long, (int Tenure, long Revision, string Payload, bool Torn)> known = new();

	private string PathFor( long account, int slot ) => $"{root}/{account:X16}/{slot}{extension}";

	internal bool TryRead( long account, out long revision, out string payload )
	{
		revision = 0;
		payload = string.Empty;
		if ( account <= 0 || Interlocked.CompareExchange( ref busy, 1, 0 ) != 0 ) return false;
		try
		{
			if ( !Current( account, out var current, out var text, out _ ) ) return false;
			revision = current;
			payload = text;
			return true;
		}
		catch ( System.Exception )
		{
			return false;
		}
		finally
		{
			Interlocked.Exchange( ref busy, 0 );
		}
	}

	internal bool TryCommit( long account, long expected, string payload, out long revision )
	{
		revision = 0;
		if ( account <= 0 || expected < 0 || expected == long.MaxValue ||
			payload is not { Length: > 0 and <= MaxChars } ||
			Interlocked.CompareExchange( ref busy, 1, 0 ) != 0 ) return false;
		try
		{
			if ( !Current( account, out var current, out _, out var torn ) || current != expected ) return false;
			if ( !DrnWriterLock.TryHold( out _ ) ) return false;

			var next = current + 1;
			var bytes = Encode( account, next, payload );
			// Reject malformed UTF-16 before opening the destination for writing.
			if ( !Decode( bytes, account, out var encodedRevision, out var encodedText ) ||
				encodedRevision != next || encodedText != payload ) return false;

			// Only replace the older, already verified slot. Never truncate the current one.
			// An account with a revision already has its folder; asking again is two more file calls on every save.
			if ( current == 0 )
			{
				FileSystem.Data.CreateDirectory( root );
				FileSystem.Data.CreateDirectory( $"{root}/{account:X16}" );
			}
			var path = PathFor( account, (int)(next & 1) );
			// Forgotten until the read-back agrees, so a failed or torn write is always reread from disk.
			known.Remove( account );
			using ( var stream = FileSystem.Data.OpenWrite( path, next <= 2 && !torn ? FileMode.CreateNew : FileMode.Create ) )
			{
				stream.Write( bytes, 0, bytes.Length );
				stream.Flush();
			}

			// Only the written slot needs reading: the other one was verified before this write and was not touched.
			if ( !ReadSlot( account, (int)(next & 1), out var saved, out var text ) || saved != next || text != payload )
				return false;
			Remember( account, next, payload, false );
			revision = next;
			return true;
		}
		catch ( System.Exception )
		{
			// An interrupted acknowledgement is ambiguous. The caller must reread.
			return false;
		}
		finally
		{
			Interlocked.Exchange( ref busy, 0 );
		}
	}

	private bool Current( long account, out long revision, out string payload, out bool torn )
	{
		var tenure = DrnWriterLock.Tenure;
		if ( tenure != 0 && known.TryGetValue( account, out var kept ) && kept.Tenure == tenure )
		{
			(revision, payload, torn) = (kept.Revision, kept.Payload, kept.Torn);
			return true;
		}
		if ( !Snapshot( account, out revision, out payload, out torn ) ) return false;
		Remember( account, revision, payload, torn );
		return true;
	}

	private void Remember( long account, long revision, string payload, bool torn )
	{
		var tenure = DrnWriterLock.Tenure;
		if ( tenure != 0 ) known[account] = (tenure, revision, payload, torn);
	}

	// A write only ever replaces the older slot, so an unreadable slot beside a valid one is a torn write that was
	// never acknowledged: the valid slot is current. Without this the account could never be read or saved again.
	// The torn slot is the next write's target; it is replaced, never trusted.
	private bool Snapshot( long account, out long revision, out string payload, out bool torn )
	{
		revision = 0;
		payload = string.Empty;
		var evenOk = ReadSlot( account, 0, out var even, out var a );
		var oddOk = ReadSlot( account, 1, out var odd, out var b );
		torn = evenOk != oddOk;
		if ( !evenOk && !oddOk ) return false;
		if ( torn )
		{
			revision = evenOk ? even : odd;
			payload = evenOk ? a : b;
			if ( !tornLogged ) Log.Warning( $"{root}: a damaged save slot was found; using the intact one. It is replaced on the next save." );
			tornLogged = true;
			return true;
		}
		if ( even == 0 && odd == 0 ) return true;
		// Only revision one can stand alone. A bad peer must not resurrect a stale base.
		if ( even > odd ? even - odd != 1 : odd - even != 1 ) return false;
		revision = even > odd ? even : odd;
		payload = even > odd ? a : b;
		return true;
	}

	private bool ReadSlot( long account, int slot, out long revision, out string payload )
	{
		revision = 0;
		payload = string.Empty;
		var path = PathFor( account, slot );
		var data = FileSystem.Data;
		if ( !data.FileExists( path ) ) return true;
		using var stream = data.OpenRead( path );
		var buffer = new byte[MaxBytes + 1];
		var used = 0;
		while ( used < buffer.Length )
		{
			var count = stream.Read( buffer, used, buffer.Length - used );
			if ( count == 0 ) break;
			used += count;
		}
		return used > 0 && used <= MaxBytes && Decode( buffer[..used], account, out revision, out payload )
			&& (revision & 1) == slot;
	}

	private byte[] Encode( long account, long revision, string payload )
	{
		var body = $"{magic}\n{account:X16}\n{revision}\n{payload}";
		var digest = System.Convert.ToBase64String( SHA256.HashData( Encoding.UTF8.GetBytes( body ) ) );
		return Encoding.UTF8.GetBytes( $"{digest}\n{body}" );
	}

	private bool Decode( byte[] bytes, long account, out long revision, out string payload )
	{
		revision = 0;
		payload = string.Empty;
		var fields = Encoding.UTF8.GetString( bytes ).Split( '\n', 5 );
		if ( fields.Length != 5 || fields[1] != magic || fields[2] != $"{account:X16}" ||
			!long.TryParse( fields[3], out revision ) || revision <= 0 ||
			fields[4].Length is 0 or > MaxChars ) return false;

		// Canonical re-encoding verifies the digest, header and exact UTF-8 together.
		if ( !bytes.SequenceEqual( Encode( account, revision, fields[4] ) ) ) return false;
		payload = fields[4];
		return true;
	}
}
#endif
