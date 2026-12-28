using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext
{
	public static partial class AddonReplacements
	{
		private const int MaxBytes = 64 * 1024;
		private const int MaxApprovals = 256;

		/// <summary>Host: the approved <c>kind:id</c> keys. A missing file approves nothing; a bad file returns null.</summary>
		internal static HashSet<string> LoadApprovals( out string error )
		{
			error = null;
			try
			{
				if ( !FileSystem.Data.FileExists( ApprovalPath ) ) return new HashSet<string>( StringComparer.Ordinal );
				var text = FileSystem.Data.ReadAllText( ApprovalPath ) ?? "";
				return ParseApprovals( text, out error );
			}
			catch ( Exception )
			{
				error = "could not be read.";
				return null;
			}
		}

		/// <summary>Parse <c>{ "Approved": [ "job:pack.id", ... ] }</c>. Unknown keys, bad entries or too many reject the file.</summary>
		internal static HashSet<string> ParseApprovals( string text, out string error )
		{
			error = "expected { \"Approved\": [ \"kind:pack.id\", ... ] }.";
			if ( text is null || text.Length > MaxBytes ) return null;
			try
			{
				using var document = JsonDocument.Parse( text, new JsonDocumentOptions { MaxDepth = 2, AllowDuplicateProperties = false } );
				var root = document.RootElement;
				if ( root.ValueKind != JsonValueKind.Object || root.GetPropertyCount() != 1
					|| !root.TryGetProperty( "Approved", out var list ) || list.ValueKind != JsonValueKind.Array
					|| list.GetArrayLength() > MaxApprovals ) return null;

				var keys = new HashSet<string>( StringComparer.Ordinal );
				foreach ( var entry in list.EnumerateArray() )
				{
					var key = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
					var split = key?.IndexOf( ':' ) ?? -1;
					error = $"\"{key}\" is not kind:pack.id with a known kind.";
					if ( split <= 0 || !Kinds.Contains( key[..split] ) || !AddonMetadata.ValidId( key[(split + 1)..] ) ) return null;
					keys.Add( key );
				}
				error = null;
				return keys;
			}
			catch ( Exception exception ) when ( exception is JsonException or InvalidOperationException or ArgumentException )
			{
				error = "is not valid JSON.";
				return null;
			}
		}
	}
}
