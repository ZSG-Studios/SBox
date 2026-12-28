using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Api
{
	/// <summary>Where an addon content entry comes from.</summary>
	public enum AddonContentSource : byte
	{
		/// <summary>A mounted GameResource (Workshop or local pack).</summary>
		Mounted = 1,
		/// <summary>Registered by a compiled server module.</summary>
		Compiled = 2,
	}

	/// <summary>
	/// One addon content entry, or one rejected catalogue. <see cref="Error"/> is null for an entry; for a rejected
	/// catalogue it holds the reason, and <see cref="Id"/> and <see cref="Name"/> are empty.
	/// <see cref="Pack"/> is the top asset folder of a mounted entry's resource (packs keep their content under their own
	/// folder), or null for compiled entries and rejected catalogues.
	/// </summary>
	public sealed record AddonContentRow( string Kind, string Id, string Name, AddonContentSource Source, string Error = null, string Pack = null )
	{
		/// <summary>True for a loaded entry; false for a rejected catalogue (see <see cref="Error"/>).</summary>
		public bool Enabled => Error is null;

		/// <summary>One plain line for staff screens: where the entry comes from, or why its catalogue was rejected.</summary>
		public string Detail => Error is not null ? $"Rejected: {Error}"
			: Source == AddonContentSource.Compiled ? "From a compiled server module"
			: Pack is null ? "From a mounted pack" : $"From the {Pack} pack";
	}

	public static partial class Rp
	{
		/// <summary>
		/// The addon content the host can see right now, for staff tools (the <c>rp_addons</c> command and Staff Admin).
		/// Host only; elsewhere the list is empty. Each catalogue is validated as a whole the same way the game loads
		/// it: one bad entry rejects that catalogue, which then shows as a single row with its <c>Error</c>.
		/// </summary>
		public static class Addons
		{
			/// <summary>Kinds in display order: job, product, vehicle, noticeboard, law, proposal, property, agenda.</summary>
			public static IReadOnlyList<string> Kinds { get; } =
				new[] { "job", "product", "vehicle", "noticeboard", "law", "proposal", "property", "agenda" };

			/// <summary>Every entry, by kind then ordinal ID.</summary>
			public static IReadOnlyList<AddonContentRow> GetAll()
			{
				if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || !Game.ActiveScene.IsValid() )
					return Array.Empty<AddonContentRow>();

				var rows = new List<AddonContentRow>();
				Add( rows, "job", Jobs, () => Packs<JobResource>( x => x.JobId, x => x.Replaces ) );
				Add( rows, "product", Products, () => Packs<ProductResource>( x => x.ProductId, x => x.Replaces ) );
				Add( rows, "vehicle", Vehicles, () => Packs<VehicleModelResource>( x => x.VehicleId, x => x.Replaces ) );
				Add( rows, "noticeboard", Noticeboards, () => Packs<NoticeboardResource>( x => x.BoardId, x => x.Replaces ) );
				Add( rows, "law", Laws, () => Packs<LawTemplateResource>( x => x.TemplateId, x => x.Replaces ) );
				Add( rows, "proposal", Proposals, () => Packs<CivicProposalResource>( x => x.ProposalId, x => x.Replaces ) );
				Add( rows, "property", PropertyGroups, () => Packs<PropertyGroupResource>( x => $"{x.MapId}/{x.GroupId}" ) );
				Add( rows, "agenda", Agendas, () => Packs<JobAgendaResource>( x => x.JobId ) );
				return rows.AsReadOnly();
			}

			/// <summary>Entries of one kind (see <see cref="Kinds"/>), or empty for an unknown kind.</summary>
			public static IReadOnlyList<AddonContentRow> GetAll( string kind ) =>
				GetAll().Where( row => string.Equals( row.Kind, kind, StringComparison.Ordinal ) ).ToArray();

			private static void Add( List<AddonContentRow> rows, string kind, Func<(IEnumerable<AddonContentRow> Rows, string Error)> read,
				Func<Dictionary<string, string>> packs )
			{
				try
				{
					var (found, error) = read();
					if ( error is not null ) rows.Add( new AddonContentRow( kind, "", "", AddonContentSource.Mounted, error ) );
					else
					{
						var folders = packs();
						rows.AddRange( found
							.Select( row => row.Source == AddonContentSource.Mounted && folders.TryGetValue( row.Id, out var pack ) ? row with { Pack = pack } : row )
							.OrderBy( row => row.Id, StringComparer.Ordinal ) );
					}
				}
				catch ( Exception )
				{
					rows.Add( new AddonContentRow( kind, "", "", AddonContentSource.Mounted, $"{kind} discovery failed." ) );
				}
			}

			/// <summary>ID → top asset folder for each mounted resource of a kind. When two resources share an ID, the one that
			/// declares it in Replaces wins, as it does in the catalogue.</summary>
			private static Dictionary<string, string> Packs<T>( Func<T, string> idOf, Func<T, string> replacesOf = null ) where T : GameResource
			{
				var map = new Dictionary<string, string>( StringComparer.Ordinal );
				foreach ( var resource in ResourceLibrary.GetAll<T>() )
				{
					if ( resource is null ) continue;
					var id = idOf( resource );
					var folder = TopFolder( resource.ResourcePath );
					if ( id is null || folder is null ) continue;
					if ( !map.ContainsKey( id ) || string.Equals( replacesOf?.Invoke( resource ), id, StringComparison.Ordinal ) )
						map[id] = folder;
				}
				return map;
			}

			private static string TopFolder( string path )
			{
				path = path?.Replace( '\\', '/' ).TrimStart( '/' );
				var slash = path?.IndexOf( '/' ) ?? -1;
				return slash > 0 ? path.Substring( 0, slash ) : null;
			}

			private static (IEnumerable<AddonContentRow>, string) Jobs()
			{
				var compiled = CompiledJobs.Entries.Select( job => job.Id ).ToHashSet( StringComparer.Ordinal );
				if ( !AddonJobCatalog.TryDiscover( new[] { "drn.citizen", "drn.courier" }, out var jobs, out var error ) )
					return (null, error);
				return (jobs.Select( job => new AddonContentRow( "job", job.Id, job.DisplayName,
					compiled.Contains( job.Id ) ? AddonContentSource.Compiled : AddonContentSource.Mounted ) ), null);
			}

			private static (IEnumerable<AddonContentRow>, string) Products()
			{
				var compiled = CompiledProducts.Entries.ToArray();
				// Approve every valid ID here: this lists what exists, not what the shop currently sells.
				var ids = ResourceLibrary.GetAll<ProductResource>().Select( x => x?.ProductId ).Concat( compiled.Select( x => x.Id ) )
					.Where( AddonMetadata.ValidId ).Distinct( StringComparer.Ordinal ).ToArray();
				if ( !ProductCatalog.TryDiscover( compiled, ids, out var catalog, out var error ) )
					return (null, error);
				var fromCode = compiled.Select( x => x.Id ).ToHashSet( StringComparer.Ordinal );
				return (catalog.Products.Select( x => new AddonContentRow( "product", x.Id, x.DisplayName,
					fromCode.Contains( x.Id ) ? AddonContentSource.Compiled : AddonContentSource.Mounted ) ), null);
			}

			private static (IEnumerable<AddonContentRow>, string) Vehicles() =>
				VehicleModelCatalog.TryDiscover( out var items, out var error )
					? (items.Select( x => new AddonContentRow( "vehicle", x.Id, x.DisplayName, AddonContentSource.Mounted ) ), null)
					: (null, error);

			private static (IEnumerable<AddonContentRow>, string) Noticeboards() =>
				NoticeboardCatalog.TryDiscover( Array.Empty<NoticeboardDefinition>(), out var items, out var error )
					? (items.Select( x => new AddonContentRow( "noticeboard", x.Id, x.Heading, AddonContentSource.Mounted ) ), null)
					: (null, error);

			private static (IEnumerable<AddonContentRow>, string) Laws() =>
				LawTemplateCatalog.TryDiscover( out var items, out var error )
					? (items.Select( x => new AddonContentRow( "law", x.Id, x.SuggestedText, AddonContentSource.Mounted ) ), null)
					: (null, error);

			private static (IEnumerable<AddonContentRow>, string) Proposals() =>
				CivicProposalCatalog.TryDiscover( out var items, out var error )
					? (items.Select( x => new AddonContentRow( "proposal", x.Id, x.Question, AddonContentSource.Mounted ) ), null)
					: (null, error);

			private static (IEnumerable<AddonContentRow>, string) PropertyGroups() =>
				PropertyGroupCatalog.TryDiscover( out var catalog, out var error )
					? (catalog.Groups.Select( x => new AddonContentRow( "property", $"{x.MapId}/{x.GroupId}", x.Title, AddonContentSource.Mounted ) ), null)
					: (null, error);

			private static (IEnumerable<AddonContentRow>, string) Agendas()
			{
				var jobs = AddonJobCatalog.Current.Select( job => job.Id ).Concat( new[] { "drn.citizen", "drn.courier" } );
				return JobAgendaCatalog.TryDiscover( jobs, out var items, out var error )
					? (items.Select( x => new AddonContentRow( "agenda", x.JobId, x.JobId, AddonContentSource.Mounted ) ), null)
					: (null, error);
			}
		}
	}
}
