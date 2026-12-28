namespace DarkRPNext;

// Dedicated host: NPC posts from darkrp/npcs/<map>.json in the server's data folder (format: DrnNpcPostRules.Parse,
// Docs/Places.md). No file means the built-in posts for the map. A malformed file places no posts at all and logs
// why once per change, so a typo never puts an NPC in a wall; fix the file and the posts appear within seconds.
internal sealed partial class DrnNpcPostsSystem
{
	private const string Folder = "darkrp/npcs";
	private string fileMap;
	private string fileText;
	private IReadOnlyList<DrnNpcPostSpec> filePosts;
	private RealTimeSince sinceFileRead = 999f;

	internal static string PathFor( string map ) => $"{Folder}/{map}.json";

	partial void LoadConfigured( string map, ref IReadOnlyList<DrnNpcPostSpec> posts )
	{
		if ( !Application.IsDedicatedServer || string.IsNullOrEmpty( map ) ) return;
		if ( map != fileMap || sinceFileRead > 10f )
		{
			sinceFileRead = 0;
			string text = null;
			try
			{
				var path = PathFor( map );
				if ( FileSystem.Data.FileExists( path ) ) text = FileSystem.Data.ReadAllText( path ) ?? "";
			}
			catch ( Exception e ) { Log.Warning( $"[drn.npcs] {PathFor( map )} unreadable: {e.Message}" ); text = fileText; }

			if ( map != fileMap || text != fileText )
			{
				fileMap = map;
				fileText = text;
				if ( text is null ) filePosts = null;
				else
				{
					filePosts = DrnNpcPostRules.Parse( text, out var error );
					if ( filePosts is null )
					{
						Log.Warning( $"[drn.npcs] {PathFor( map )}: {error}. No NPC posts placed until it's fixed." );
						filePosts = Array.Empty<DrnNpcPostSpec>();
					}
					else Log.Info( $"[drn.npcs] {PathFor( map )}: {filePosts.Count} posts" );
				}
			}
		}
		if ( filePosts is not null ) posts = filePosts;
	}
}
