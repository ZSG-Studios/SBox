using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Public display data for one vehicle ID, read from the mounted vehicle resources on this client.
/// The host still decides ownership and every action; this only picks a picture and a name.
/// </summary>
internal static class GarageVehicleArt
{
	private static Dictionary<string, VehicleModel> byId;
	private static RealTimeSince sinceDiscover;

	/// <summary>The catalog name, or a readable form of the ID (pack.city_sedan → City sedan). Never empty.</summary>
	public static string NameOf( string modelId )
	{
		if ( Find( modelId )?.DisplayName is { Length: > 0 } name ) return name;
		var id = modelId ?? "";
		var tail = id[(id.LastIndexOf( '.' ) + 1)..].Replace( '_', ' ' ).Trim();
		return tail.Length == 0 ? "Vehicle" : char.ToUpperInvariant( tail[0] ) + tail[1..];
	}

	/// <summary>The catalog entry for an ID, or null if this client has no matching resource.</summary>
	public static VehicleModel Find( string modelId )
	{
		if ( string.IsNullOrEmpty( modelId ) ) return null;
		// A missing ID can mean resources mounted after the last scan: rescan at most every 5 seconds.
		if ( byId is null || (!byId.ContainsKey( modelId ) && sinceDiscover > 5f) )
		{
			sinceDiscover = 0;
			byId = VehicleModelCatalog.TryDiscover( out var vehicles, out _ )
				? vehicles.ToDictionary( v => v.Id, StringComparer.Ordinal )
				: new Dictionary<string, VehicleModel>( StringComparer.Ordinal );
		}
		return byId.GetValueOrDefault( modelId );
	}
}

/// <summary>
/// Model picture for a garage card. Streams through <see cref="ThumbnailLoader"/> only while visible,
/// so a 32-row page never renders every thumbnail on the frame it opens.
/// </summary>
public sealed class GarageVehicleThumb : Panel
{
	private string modelId;
	private string applied;
	private IconPanel fallback;

	/// <summary>The vehicle catalog ID (pack.vehicle) from the host's fleet row.</summary>
	public string ModelId
	{
		get => modelId;
		set
		{
			if ( modelId == value ) return;
			modelId = value;
			applied = null;
		}
	}

	/// <summary>Detail-panel size (larger picture) instead of the fleet-card size.</summary>
	public bool Large
	{
		get => HasClass( "large" );
		set => SetClass( "large", value );
	}

	public GarageVehicleThumb()
	{
		AddClass( "garage-thumb" );
		fallback = new IconPanel { Parent = this, Text = "directions_car" };
		fallback.AddClass( "garage-thumb-fallback" );
		fallback.AddClass( "drn-icon" );
		fallback.AddClass( "drn-muted" );
		fallback.Style.Display = DisplayMode.None;
	}

	public override void Tick()
	{
		base.Tick();
		// The prefab shows the whole car; the model alone can be just its rig (the body comes from another model).
		var car = GarageVehicleArt.Find( modelId );
		var path = car?.PrefabPath ?? car?.ModelPath;
		var icon = string.IsNullOrEmpty( path ) ? "" : $"thumb:{path}";
		if ( icon == applied ) return;
		if ( icon.Length == 0 )
		{
			Show( null, missing: true );
			applied = icon;
			return;
		}

		switch ( ThumbnailLoader.Get( icon, IsVisible, out var texture ) )
		{
			case ThumbnailLoader.State.Ready:
				Show( texture, missing: false );
				applied = icon;
				break;
			case ThumbnailLoader.State.Failed:
				Show( null, missing: true );
				applied = icon;
				break;
			default:
				SetClass( "thumb-loading", true );
				break;
		}
	}

	private void Show( Texture texture, bool missing )
	{
		Style.SetBackgroundImage( texture );
		SetClass( "thumb-loading", false );
		SetClass( "thumb-missing", missing );
		fallback.Style.Display = missing ? DisplayMode.Flex : DisplayMode.None;
	}
}
