using System;
using System.Collections.Generic;
using System.Linq;
#if SERVER
using System.Text.Json;
#endif
using Sandbox;

namespace DarkRPNext
{
	/// <summary>
	/// Explicit replacement of mounted addon content. A resource may declare <c>Replaces</c> equal to its own ID; when
	/// exactly two mounted resources share that ID and only one declares it, that one wins, provided the server owner
	/// approved <c>kind:id</c> in <c>darkrp/addons/replacements.json</c>. Every other clash still rejects the catalogue,
	/// as before. Compiled registrations and built-in IDs are never replaced.
	/// On the host the approval is required; a client only previews metadata, so there the declaration alone is enough
	/// and the host stays the authority.
	/// </summary>
	public static class AddonReplacements
	{
		/// <summary>The server owner's approval file, under the data folder.</summary>
		public const string ApprovalPath = "darkrp/addons/replacements.json";

		private const int MaxBytes = 64 * 1024;
		private const int MaxApprovals = 256;

		/// <summary>
		/// Drop the entries an approved replacement supersedes. Returns null (with <paramref name="error"/>) when a
		/// declaration is invalid or not approved; otherwise the items to build from, in their original order.
		/// </summary>
		internal static IReadOnlyList<T> Apply<T>( string kind, IEnumerable<T> items, Func<T, string> idOf, Func<T, string> replacesOf,
			out string error ) where T : class
		{
			error = null;
			if ( items is null ) return null;
			var list = items.ToList();
			var declared = list.Where( x => x is not null && !string.IsNullOrEmpty( replacesOf( x ) ) ).ToList();
			if ( declared.Count == 0 ) return list;

#if SERVER
			HashSet<string> approved = null;
#endif
			// Resources compare by reference.
			var drop = new HashSet<T>();
			foreach ( var item in declared )
			{
				var id = idOf( item );
				var target = replacesOf( item );
				error = $"{kind} {id} declares Replaces \"{target}\"; Replaces must equal its own ID.";
				if ( !string.Equals( id, target, StringComparison.Ordinal ) || !AddonMetadata.ValidId( id ) ) return null;

				var rivals = list.Where( x => x is not null && !ReferenceEquals( x, item )
					&& string.Equals( idOf( x ), id, StringComparison.Ordinal ) ).ToList();
				error = $"{kind} {id} declares Replaces but there is nothing to replace.";
				if ( rivals.Count == 0 ) return null;
				error = $"More than one {kind} replaces {id}.";
				if ( rivals.Count > 1 || rivals.Any( x => !string.IsNullOrEmpty( replacesOf( x ) ) ) ) return null;

#if SERVER
				string reason = null;
				approved ??= LoadApprovals( out reason );
				error = reason is null
					? $"{kind} {id} replaces another addon's {kind}, but the server owner hasn't approved \"{kind}:{id}\" in {ApprovalPath}."
					: $"{ApprovalPath}: {reason}";
				if ( approved is null || !approved.Contains( $"{kind}:{id}" ) ) return null;
#endif
				drop.Add( rivals[0] );
			}

			error = null;
			return list.Where( x => x is null || !drop.Contains( x ) ).ToList();
		}

#if SERVER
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
#endif

		/// <summary>Kinds that accept a replacement declaration.</summary>
		internal static readonly HashSet<string> Kinds = new( StringComparer.Ordinal )
			{ "job", "product", "vehicle", "noticeboard", "law", "proposal" };
	}
}
