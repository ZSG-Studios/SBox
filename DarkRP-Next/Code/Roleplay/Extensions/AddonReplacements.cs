using System;
using System.Collections.Generic;
using System.Linq;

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
	public static partial class AddonReplacements
	{
		/// <summary>The server owner's approval file, under the data folder.</summary>
		public const string ApprovalPath = "darkrp/addons/replacements.json";

		// Implemented on the host (MountedPacks.Server.cs); erased elsewhere.
		static partial void CheckPacks( ref string error );

		/// <summary>
		/// Drop the entries an approved replacement supersedes. Returns null (with <paramref name="error"/>) when a
		/// declaration is invalid or not approved; otherwise the items to build from, in their original order.
		/// </summary>
		internal static IReadOnlyList<T> Apply<T>( string kind, IEnumerable<T> items, Func<T, string> idOf, Func<T, string> replacesOf,
			out string error ) where T : class
		{
			error = null;
			if ( items is null ) return null;
			CheckPacks( ref error );
			if ( error is not null ) return null;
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

		/// <summary>Kinds that accept a replacement declaration.</summary>
		internal static readonly HashSet<string> Kinds = new( StringComparer.Ordinal )
			{ "job", "product", "vehicle", "noticeboard", "law", "proposal" };
	}
}
