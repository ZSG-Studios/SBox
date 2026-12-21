
/// <summary>
/// Browse DarkRP building pieces and local prop sets.
/// </summary>
[Title( "#spawnmenu.tab.spawnlists" ), Order( 0 ), Icon( "view_list" )]
public partial class PropsPage : BaseSpawnMenu
{
	protected override void Rebuild()
	{
		var builder = AddOption( "carpenter", "Building Props", () => new BuilderPage() );
		builder.Key = "builder";
		foreach ( var category in BuilderCatalog.Categories )
		{
			if ( !BuilderCatalog.All.Any( x => x.Category == category && DarkRPNext.DrnSpawnPolicy.AllowsBuilder( x.Id ) ) ) continue;
			AddOption( builder, new SpawnMenuOption
			{
				Name = category,
				Key = $"builder/{category}",
				Icon = "category",
				PanelCreator = () => new BuilderPage { Category = category }
			} );
		}

		foreach ( var list in DarkRPNext.DrnSpawnPolicy.Sets() )
			AddBuildingSet( builder, list );
	}

	void AddBuildingSet( SpawnMenuOption builder, SpawnlistResource list )
	{
		var key = System.IO.Path.GetFileNameWithoutExtension( list.ResourcePath );
		if ( list?.Items?.Any( item => item?.Kind == SpawnlistItemKind.Item && DarkRPNext.DrnSpawnPolicy.Allows( item.GetIdent() ) ) != true )
			return;

		AddOption( builder, new SpawnMenuOption
		{
			Name = list.DisplayName,
			Key = $"builder/{key}",
			Icon = list.Icon,
			IconTexture = list.IconImage,
			Tokenize = false,
			PanelCreator = () => new SpawnlistView { Resource = list }
		} );
	}

}
