#if SERVER
using System;
using Sandbox;

namespace DarkRPNext;

/// <summary>Fitted windows survive a restart on a dedicated server: darkrp/windows/&lt;map&gt;.json.</summary>
internal sealed partial class DowntownGlass
{
	private const string SaveRoot = "darkrp/windows";
	private static string SavePath => $"{SaveRoot}/{DowntownOpenings.MapId}.json";
	private static DowntownGlassBook book;
	private static DowntownGlassBook Book => book ??= new DowntownGlassBook(
		() => FileSystem.Data.FileExists( SavePath ) ? FileSystem.Data.ReadAllText( SavePath ) ?? "" : null,
		text =>
		{
			if ( !DrnWriterLock.TryHold( out var refusal ) ) throw new InvalidOperationException( refusal );
			FileSystem.Data.CreateDirectory( SaveRoot );
			FileSystem.Data.WriteAllText( SavePath, text );
		},
		message => Log.Warning( $"[drn.windows] {SavePath}: {message}" ) );

	// DowntownWindows names each pane root after its surveyed opening.
	private string SavedId
	{
		get
		{
			const string prefix = "Downtown window ";
			var name = GameObject.Name;
			return name.StartsWith( prefix, StringComparison.Ordinal ) ? name[prefix.Length..] : null;
		}
	}

	private void RestoreSaved()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Upgrade != WindowUpgrade.None ) return;
		Upgrade = Book.Get( SavedId );
	}

	private void KeepSaved() => Book.Set( SavedId, Upgrade );
}
#endif
