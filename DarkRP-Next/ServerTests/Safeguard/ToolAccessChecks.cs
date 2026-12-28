// The operator's building-tools.json: tools off, tools per job, and the sign limits.
static class ToolAccessChecks
{
	public static void Run( Action<bool, string> check )
	{
		var player = new Connection();
		void Load( string json )
		{
			if ( json is null ) FileSystem.Data.Files.Remove( DrnToolAccess.File );
			else FileSystem.Data.Files[DrnToolAccess.File] = json;
			RpConfig.Current = new();
		}
		var jobs = DarkRPNext.Api.Rp.Jobs.Held;

		Load( null );
		check( DrnToolAccess.Allows( "SignTool", player ) && DrnToolAccess.Current is { SignsPerPlayer: 10, SignLineLength: 64 },
			"without a file every tool is on and signs have the default limits" );

		Load( """{ "Tools": { "SurfaceTool": { "Enabled": false }, "SignTool": { "BlockedJobs": ["drn.citizen"] }, "StackTool": { "OnlyJobs": ["drn.builder"] } }, "SignsPerPlayer": 3, "SignLineLength": 500, }""" );
		check( DrnToolAccess.Check( "SurfaceTool", player ) == DrnBuildRefusal.ToolNotApproved, "a tool switched off is refused for everyone" );
		check( DrnToolAccess.Check( "SignTool", player ) == DrnBuildRefusal.ToolJob, "a tool with a job rule waits until the job is known" );
		jobs[player] = "drn.citizen";
		check( DrnToolAccess.Check( "SignTool", player ) == DrnBuildRefusal.ToolJob && DrnToolAccess.Check( "StackTool", player ) == DrnBuildRefusal.ToolJob,
			"a blocked job and a job not on the list are refused" );
		jobs[player] = "drn.builder";
		check( DrnToolAccess.Allows( "SignTool", player ) && DrnToolAccess.Allows( "StackTool", player ) && DrnToolAccess.Allows( "BuilderTool", player ),
			"after a job change the tools of that job open; tools not named stay on" );
		check( DrnToolAccess.Current is { SignsPerPlayer: 3, SignLineLength: 64 }, "a sign limit is read, one out of range keeps its default" );

		Load( "{" );
		check( DrnToolAccess.Check( "SurfaceTool", player ) == DrnBuildRefusal.ToolNotApproved, "a broken file never opens a closed tool" );
		Load( """{ "Tools": { "SignTool": { "Enabled": "no" }, "WeldTool": { "Enabled": true } } }""" );
		check( DrnToolAccess.Check( "SignTool", player ) == DrnBuildRefusal.ToolNotApproved && DrnToolAccess.Allows( "SurfaceTool", player )
			&& !DrnToolAccess.Current.Tools.ContainsKey( "WeldTool" ), "a wrong entry closes that tool only, and no unapproved tool gets in" );

		Load( null );
		jobs.Clear();
	}
}
