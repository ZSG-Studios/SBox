#if !SERVER
using DarkRPNext;

/// <summary>Editor dev session stand-in for the current objective: <c>rp_dev_objective "text"</c> sets it ("" clears).</summary>
public sealed partial class GameManager
{
	private static string devObjective = "";

	partial void DevObjectiveRequest( Connection caller, Guid request )
	{
		if ( DevSessionFor( caller ) is null || request == Guid.Empty ) return;
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveObjective( Connection.Local.Id, request, devObjective, devObjective.Length > 0 ? "dev" : "" );
	}

	[ConCmd( "rp_dev_objective", Help = "Editor dev session: set the current objective shown on Home (empty clears)." )]
	public static void DevSetObjective( string text = "" )
	{
		if ( !DrnDevSession.Active || Current is not { } manager ) return;
		text = (text ?? "").Trim();
		devObjective = text.Length > ObjectiveMaxLength ? text[..ObjectiveMaxLength] : text;
		using ( Rpc.FilterInclude( Connection.Local ) )
			manager.ReceiveObjective( Connection.Local.Id, Guid.Empty, devObjective, devObjective.Length > 0 ? "dev" : "" );
	}
}
#endif
