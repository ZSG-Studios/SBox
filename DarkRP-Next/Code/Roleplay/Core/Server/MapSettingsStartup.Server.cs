namespace DarkRPNext;

/// <summary>Bind server settings to the actual loaded map, including fallback after a failed launch map.</summary>
internal sealed class MapSettingsStartup : GameObjectSystem<MapSettingsStartup>, ISceneStartup
{
	private static object latestStartup;

	private object startup;
	private bool pending;
	private bool deferred;
	private bool selecting;
	private MapInstance boundMap;
	private string boundId;

	public MapSettingsStartup( Scene scene ) : base( scene )
	{
		// Runs before the roleplay ticks (DrnServerTicks, order 0), as the former Sandbox GameManager hook did.
		if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, -2, () =>
		{
			if ( Scene == Game.ActiveScene ) AdvanceSelection();
		}, "Launch map settings" );
	}

	void ISceneStartup.OnHostInitialize()
	{
		if ( !Application.IsDedicatedServer || Game.IsOnMenu ) return;

		// BuildScene signals host initialization before the launch map's loading task finishes.
		latestStartup = startup = new object();
		boundMap = null;
		boundId = null;
		pending = true;
		selecting = false;
		deferred = Scene.IsLoading;
		if ( deferred )
		{
			RpConfig.DeferMapSelection();
			return;
		}
		AdvanceSelection();
	}

	internal void AdvanceSelection()
	{
		var attempt = startup;
		if ( !pending || selecting || latestStartup != attempt || !Application.IsDedicatedServer
			|| Game.IsOnMenu || Scene.IsLoading ) return;

		selecting = true;
		try
		{
			var map = LaunchMap();
			var id = map?.MapName;
			if ( latestStartup != attempt ) return;
			if ( string.IsNullOrEmpty( id ) )
			{
				if ( !deferred ) RpConfig.DeferMapSelection();
				deferred = true;
				return;
			}

			// Attempt a real ID once. A malformed ID or failed file read requires operator correction.
			pending = false;
			var selected = RpConfig.SelectMap( id );
			if ( latestStartup != attempt ) return;
			var replaced = Scene.IsLoading || !ReferenceEquals( map, LaunchMap() ) || map.MapName != id;
			if ( latestStartup != attempt ) return;
			if ( replaced )
			{
				RpConfig.DeferMapSelection();
				deferred = true;
				pending = true;
				return;
			}

			boundMap = map;
			boundId = id;
			if ( !selected )
				Log.Warning( "Map settings could not be selected. Check the loaded launch map and rp_settings_status." );
			else if ( RpConfig.ValidatedSettingsForMap( id ) is not null )
				Log.Info( $"Map settings bound to {RpConfig.NormalizeMapId( id )}." );
		}
		finally
		{
			if ( startup == attempt ) selecting = false;
		}
	}

	internal bool ReadyForAdmission()
	{
		AdvanceSelection();
		var attempt = startup;
		return attempt is not null && latestStartup == attempt && !pending && !selecting
			&& Application.IsDedicatedServer && !Game.IsOnMenu && !Scene.IsLoading
			&& boundMap is not null && ReferenceEquals( boundMap, LaunchMap() ) && boundMap.MapName == boundId
			&& latestStartup == attempt && RpConfig.ValidatedSettingsForMap( boundId ) is not null;
	}

	private MapInstance LaunchMap()
	{
		MapInstance selected = null;
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || map.Scene != Scene || !map.Active || !map.UseMapFromLaunch || !map.IsLoaded ) continue;
			if ( selected is not null ) return null;
			selected = map;
		}
		return selected;
	}
}
