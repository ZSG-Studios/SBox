using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using System.Text.Json.Serialization;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>The City page's Map tab: a drawn top-down map beside the Places list (project rule "City map").
/// It shows filtered places, the player's position and facing, their current parcel drop, emergency calls for
/// on-duty paramedics and party members. Pins sit on the menu, never in the world. The map fits
/// whatever is shown, north (world +X) up; until Assets ships an overview picture the backdrop is a plain surface.</summary>
public partial class DrnCityPage
{
	private const string MapTab = "map";
	private const string CourierPinId = "courier:destination";
	/// <summary>Width over height before the map has been laid out once.</summary>
	private const float MapAspectDefault = 1.6f;
	/// <summary>The map never zooms in closer than this many metres top to bottom, so two pins side by side stay apart.</summary>
	private const float MapMinMetres = 60f;
	/// <summary>Margin around the outermost pins, as a share of the span.</summary>
	private const float MapMargin = 1.2f;

	private enum PinKind { Place, Call, Party, Courier, You }

	private readonly record struct MapPin( string Id, PinKind Kind, string Icon, string Title, string Detail, float Left, float Top, float Turn );

	private CivicViewer courierSelection;
	private string mapChosen;
	private int mapShape;
	private Vector3? renderedCourier;
	private RealTimeSince sinceMap;
	// The last fit: map centre (world), world units top to bottom, width over height. The overview picture follows it.
	private (float X, float Y, float Tall, float Aspect) mapFit;

	private float MapAspect()
	{
		var rect = mapArea.IsValid() ? mapArea.Box.Rect : default;
		return rect.Width > 1f && rect.Height > 1f ? rect.Width / rect.Height : MapAspectDefault;
	}

	/// <summary>Every pin, placed in percent of the map box. The player's own pin is last so it draws on top.</summary>
	private List<MapPin> MapPins( Vector3? courierDrop )
	{
		// A click or tab change can render a destination between two map polls.
		renderedCourier = courierDrop;
		if ( mapChosen == CourierPinId && (!courierDrop.HasValue || courierSelection?.Current != true) )
		{
			mapChosen = null;
			courierSelection = null;
		}
		var points = new List<(string Id, PinKind Kind, string Icon, string Title, string Detail, Vector3 At, float Yaw)>();
		foreach ( var view in ShownPlaces() )
		{
			if ( !view.Row.HasPosition ) continue;
			points.Add( (view.Row.Id, PinKind.Place, PlaceIcon( view.Row ), view.Row.Name,
				$"{PlaceDetail( view.Row )} · {PlaceStaffing( view.Row ).Text} · {PlaceDistance( view )}", new Vector3( view.Row.X, view.Row.Y, view.Row.Z ), 0f) );
		}
		foreach ( var call in EmsCalls() )
		{
			points.Add( ("call:" + call.Call.Id, PinKind.Call, "emergency", CallTitle( call.Call ),
				$"{CallDetail( call )} · {PlaceDistance( call.Where )}", new Vector3( call.Call.X, call.Call.Y, call.Call.Z ), 0f) );
		}
#if !SERVER
		var player = Player.FindLocalPlayer();
		foreach ( var mate in GameManager.LocalPartyPins() )
		{
			var where = View( new DrnBusinessDirectoryRow( "", mate.Name, "", DrnBusinessGroup.Government, 0, "", true,
				DrnBusinessStaffing.Npc, 0, true, 0, true, mate.Position.x, mate.Position.y, mate.Position.z ),
				player.IsValid(), player.IsValid() ? player.WorldPosition : Vector3.Zero, player.IsValid() ? player.EyeTransform.Rotation.Yaw() : 0f );
			points.Add( ("party:" + mate.Account, PinKind.Party, mate.Leader ? "star" : "person", mate.Name,
				$"{(mate.Leader ? "Party leader" : "Party member")} · {PlaceDistance( where )}", mate.Position, 0f) );
		}
		if ( courierDrop is { } destination )
		{
			var title = Game.Language?.GetPhrase( "drn.courier.drop" ) ?? "Parcel drop";
			points.Add( (CourierPinId, PinKind.Courier, "local_shipping", title, null, destination, 0f) );
		}
		if ( player.IsValid() )
			points.Add( ("you", PinKind.You, "navigation", "You", "Where you are and which way you face", player.WorldPosition, player.EyeTransform.Rotation.Yaw()) );
#endif
		if ( points.Count == 0 ) return new List<MapPin>();

		// North (+X) up and +Y to the left, one scale on both axes so distances read true.
		var minX = points.Min( p => p.At.x );
		var maxX = points.Max( p => p.At.x );
		var minY = points.Min( p => p.At.y );
		var maxY = points.Max( p => p.At.y );
		var aspect = MapAspect();
		var tall = MathF.Max( MathF.Max( maxX - minX, (maxY - minY) / aspect ), MapMinMetres / 0.0254f ) * MapMargin;
		var centreX = (minX + maxX) * 0.5f;
		var centreY = (minY + maxY) * 0.5f;
		mapFit = (centreX, centreY, tall, aspect);
		return points.Select( p => new MapPin( p.Id, p.Kind, p.Icon, p.Title, p.Detail,
				50f + (centreY - p.At.y) / (tall * aspect) * 100f,
				50f + (centreX - p.At.x) / tall * 100f,
				-p.Yaw ) )
			.ToList();
	}

#if !SERVER
	// LocalServices is cached on the manager. A replacement connection can inherit
	// that cache, so require a fresh owner-only snapshot before showing a pre-existing parcel.
	private CityOverlay.Audience mapAudience;
	private DrnServicesState unverifiedServices;
	private const int ParcelRequestLimit = 4;
	private int parcelRequests;
	private double nextParcelRequest;

	private void BindMapServices()
	{
		if ( mapAudience?.IsBound != true )
		{
			mapAudience = null;
			unverifiedServices = null;
			parcelRequests = 0;
			nextParcelRequest = 0;
			if ( Connection.Local is not { } local || !CityOverlay.HasSession( GameManager.Current, local.Id ) ) return;
			mapAudience = new( GameManager.Current, local, local.Id );
			var cached = GameManager.LocalServices;
			if ( cached.Parcel is null ) return;
			unverifiedServices = cached;
		}

		if ( unverifiedServices is null ) return;
		if ( !ReferenceEquals( unverifiedServices, GameManager.LocalServices ) )
		{
			unverifiedServices = null;
			return;
		}

		// Service actions share a host throttle of up to five seconds. Allow three
		// retries after 6, 12 and 24 seconds, then wait for a push or another visit.
		var now = RealTime.NowDouble;
		if ( parcelRequests >= ParcelRequestLimit || now < nextParcelRequest ) return;
		parcelRequests++;
		nextParcelRequest = now + (parcelRequests switch { 2 => 12, 3 => 24, _ => 6 });
		GameManager.RequestServices();
	}

#endif

	private Vector3? CourierMapDestination()
	{
#if !SERVER
		if ( Connection.Local is not { } local || !CityOverlay.HasSession( GameManager.Current, local.Id ) ) return null;
		var services = GameManager.LocalServices;
		if ( mapAudience?.IsBound == true && !ReferenceEquals( services, unverifiedServices )
			&& services.Parcel is { } parcel && parcel.Id != Guid.Empty && parcel.Drop.IsFinite )
			return parcel.Drop;
		if ( DarkRPNext.Api.CourierActions.TryGetDestination( out var destination ) && destination.IsFinite )
			return destination;
#endif
		return null;
	}

	private static string PinClass( MapPin pin, bool chosen ) =>
		"drn-row drn-city-pin " + (pin.Kind switch
		{
			PinKind.You => "you",
			PinKind.Call => "call",
			PinKind.Party => "party",
			PinKind.Courier => "courier",
			_ => "place",
		}) + (chosen ? " selected" : "");

	private static string PinTint( PinKind kind ) => kind switch
	{
		PinKind.You => "drn-icon drn-accent-text",
		PinKind.Call => "drn-icon drn-danger-text",
		PinKind.Party => "drn-icon drn-success-text",
		PinKind.Courier => "drn-icon drn-warning-text",
		_ => "drn-icon",
	};

	private static string PinStyle( MapPin pin ) =>
		FormattableString.Invariant( $"left: {pin.Left:0.##}%; top: {pin.Top:0.##}%;" );

	private static string PinTurn( MapPin pin ) =>
		pin.Kind == PinKind.You ? FormattableString.Invariant( $"transform: rotate({pin.Turn:0}deg);" ) : null;

	private void ChooseMapPin( string id, CivicViewer viewer )
	{
		if ( id == CourierPinId && (viewer?.Current != true || !CourierMapDestination().HasValue) ) return;
		mapChosen = mapChosen == id ? null : id;
		courierSelection = mapChosen == CourierPinId ? viewer : null;
		Changed();
	}

	/// <summary>While the Map tab is open, refresh moving pins and route changes.</summary>
	private void TickMap()
	{
		if ( tab != MapTab || !IsVisible )
		{
#if !SERVER
			// Keep the stale snapshot hidden and retain the cooldown across quick tab switches.
			if ( parcelRequests >= ParcelRequestLimit ) parcelRequests = 0;
#endif
			return;
		}
		if ( sinceMap < 0.5f ) return;
		sinceMap = 0;
		var shape = HashCode.Combine( (int)MathF.Round( MapAspect() * 10f ), EmsCalls().Count );
#if !SERVER
		BindMapServices();
		foreach ( var mate in GameManager.LocalPartyPins() )
			shape = HashCode.Combine( shape, mate.Account, (int)(mate.Position.x * 0.0254f), (int)(mate.Position.y * 0.0254f) );
#endif
		if ( (mapChosen != CourierPinId || courierSelection?.Current == true) &&
			shape == mapShape && Nullable.Equals( renderedCourier, CourierMapDestination() ) ) return;
		mapShape = shape;
		Changed();
	}
}

/// <summary>The Map tab's backdrop: Assets' top-down render of the downtown map (image up = world +X, right = world -Y),
/// with its frame in a JSON file beside it. Other maps, or a missing file, keep the plain surface.</summary>
public partial class DrnCityPage
{
	private const string OverviewMap = "thieves.rpdowntown3t";
	private const string OverviewImage = "textures/drn/map/downtown_overview.png";
	private const string OverviewFrameFile = "textures/drn/map/downtown_overview.json";

	private sealed class OverviewFrame
	{
		[JsonPropertyName( "centerX" )] public float CenterX { get; set; }
		[JsonPropertyName( "centerY" )] public float CenterY { get; set; }
		[JsonPropertyName( "worldSize" )] public float WorldSize { get; set; }
	}

	private static OverviewFrame overviewFrame;
	private static bool overviewRead;

	/// <summary>The downtown overview frame, or null when this isn't downtown or the files aren't shipped.</summary>
	private static OverviewFrame MapOverview()
	{
		if ( Game.ActiveScene is not { } scene || !scene.GetAllComponents<MapInstance>().Any( m => m.IsValid() && m.Active && m.MapName == OverviewMap ) )
			return null;
		if ( overviewRead ) return overviewFrame;
		overviewRead = true;
		try
		{
			if ( FileSystem.Mounted.FileExists( OverviewImage ) && FileSystem.Mounted.FileExists( OverviewFrameFile ) )
			{
				var frame = Json.Deserialize<OverviewFrame>( FileSystem.Mounted.ReadAllText( OverviewFrameFile ) );
				if ( frame is { WorldSize: > 0f } ) overviewFrame = frame;
			}
		}
		catch ( Exception )
		{
			overviewFrame = null;
		}
		return overviewFrame;
	}

	/// <summary>Places the overview picture under the pins with the same fit, in percent of the map box (clipped by it).</summary>
	private string OverviewStyle()
	{
		if ( MapOverview() is not { } frame || mapFit.Tall <= 0f ) return null;
		var wide = mapFit.Tall * mapFit.Aspect;
		var left = 50f + (mapFit.Y - (frame.CenterY + frame.WorldSize * 0.5f)) / wide * 100f;
		var top = 50f + (mapFit.X - (frame.CenterX + frame.WorldSize * 0.5f)) / mapFit.Tall * 100f;
		return FormattableString.Invariant(
			$"background-image: url({OverviewImage}); left: {left:0.##}%; top: {top:0.##}%; width: {frame.WorldSize / wide * 100f:0.##}%; height: {frame.WorldSize / mapFit.Tall * 100f:0.##}%;" );
	}
}
