#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>One visit to a parent-approved recipe list. Selection requests review only.</summary>
public sealed class DrnPieceCatalogue
{
	public sealed record Approval( string Id, bool Permitted, bool? Available, Texture Preview = null );

	public sealed class Snapshot
	{
		public Guid Visit { get; }
		public long Version { get; }
		public bool ModeAvailable { get; }
		public IReadOnlyList<Approval> Rows { get; }

		public Snapshot( Guid visit, long version, bool modeAvailable, IReadOnlyList<Approval> rows )
		{
			Visit = visit;
			Version = version;
			ModeAvailable = modeAvailable;
			var copy = new Approval[rows?.Count ?? 0];
			for ( int i = 0; i < copy.Length; i++ ) copy[i] = rows[i];
			Rows = Array.AsReadOnly( copy );
		}
	}

	public sealed class Projection
	{
		public Guid Visit { get; }
		public IReadOnlyList<DrnConstruction.Entry> Entries { get; }
		public Func<bool> CanAct { get; }
		public Action<string> Selected { get; }

		internal Projection( DrnPieceCatalogue owner, Snapshot snapshot )
		{
			Visit = snapshot.Visit;
			var permissions = new Dictionary<string, Approval>( StringComparer.Ordinal );
			foreach ( var row in snapshot.Rows )
			{
				if ( row == null || string.IsNullOrWhiteSpace( row.Id ) ) continue;
				// Reject every occurrence of an ambiguous ID, even a denied duplicate.
				permissions[row.Id] = permissions.ContainsKey( row.Id ) ? null : row;
			}

			var seen = new HashSet<string>( StringComparer.Ordinal );
			var ambiguous = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var piece in BuilderCatalog.All )
				if ( piece != null && !seen.Add( piece.Id ) ) ambiguous.Add( piece.Id );

			var entries = new List<DrnConstruction.Entry>();
			var selectable = new Dictionary<string, BuilderCatalog.Piece>( StringComparer.Ordinal );
			foreach ( var piece in BuilderCatalog.All )
			{
				if ( piece == null || string.IsNullOrWhiteSpace( piece.Id ) || ambiguous.Contains( piece.Id ) ||
					!permissions.TryGetValue( piece.Id, out var approval ) || approval?.Permitted != true ||
					!ReferenceEquals( BuilderCatalog.Find( piece.Id ), piece ) ) continue;

				var size = piece.Size;
				var dimensions = FormattableString.Invariant( $"{size.x:0.####} × {size.y:0.####} × {size.z:0.####} builder units" );
				if ( piece.Angle != 0 ) dimensions += FormattableString.Invariant( $" · {piece.Angle:0.####}°" );
				entries.Add( new DrnConstruction.Entry( piece.Id, Label( piece.Kind ), piece.Category,
					approval.Permitted, approval.Available, Description: dimensions,
					Icon: approval.Preview, Preview: approval.Preview ) );
				if ( approval.Available == true ) selectable.Add( piece.Id, piece );
			}

			Entries = Array.AsReadOnly( entries.ToArray() );
			CanAct = () => ReferenceEquals( owner.Read(), this );
			if ( owner.review != null )
			{
				Selected = id =>
				{
					if ( id == null || !selectable.TryGetValue( id, out var piece ) ||
						!ReferenceEquals( BuilderCatalog.Find( id ), piece ) || !CanAct() ) return;
					owner.review( snapshot, piece );
				};
			}
		}

		private static string Label( BuilderCatalog.Shape shape ) => shape switch
		{
			BuilderCatalog.Shape.Carved => "Triangle Frame",
			BuilderCatalog.Shape.Ring => "Disc",
			BuilderCatalog.Shape.Bend => "Bent Tube",
			BuilderCatalog.Shape.BoxFrame => "Box Frame",
			BuilderCatalog.Shape.HalfPipe => "Half Pipe",
			BuilderCatalog.Shape.PlateHole => "Plate With Hole",
			BuilderCatalog.Shape.MirroredCone => "Double Cone",
			BuilderCatalog.Shape.QuarterDome => "Half Dome",
			_ => shape.ToString()
		};
	}

	private readonly Guid visit;
	private readonly Func<Snapshot> current;
	private readonly Action<Snapshot, BuilderCatalog.Piece> review;
	private Snapshot observed;
	private Projection projection;
	private long highest = -1;

	public DrnPieceCatalogue( Guid visit, Func<Snapshot> current, Action<Snapshot, BuilderCatalog.Piece> review )
	{
		this.visit = visit;
		this.current = current;
		this.review = review;
	}

	/// <summary>Bind the four properties together. Clear the parent view on null.</summary>
	public Projection Read()
	{
		var next = current?.Invoke();
		if ( ReferenceEquals( observed, next ) ) return projection;
		observed = next;
		projection = null;
		if ( next == null || visit == Guid.Empty || next.Visit != visit || next.Version <= highest ) return null;
		highest = next.Version;
		if ( next.ModeAvailable ) projection = new Projection( this, next );
		return projection;
	}
}
#endif
