using System;
using System.IO;
using System.Text;
using DarkRPNext;

// U5-09: the real saved-equipment store (DrnEquipmentStore over DrnRevisionStore) keeps each account's gear record,
// apart from the hotbar layout, and hands it back after a reconnect or restart.
internal static class EquipmentStoreChecks
{
	internal static void Run( Action<bool, string> check )
	{
		const long account = 76561198000770001;
		// As LayoutStoreChecks: directories on, and off the dedicated host the writer lock lets commits through.
		var data = FileSystem.Data;
		var (dedicated, directories) = (Application.IsDedicatedServer, data.AllowDirectories);
		(Application.IsDedicatedServer, data.AllowDirectories) = (false, true);
		var write = data.OnWrite;
		var row = data.OpenRow;
		data.OpenRow = null;
		data.OnWrite = ( path, mode ) => new Row( bytes => data.Rows[path] = Encoding.UTF8.GetString( bytes ) );
		check( DrnEquipmentStore.TryRead( account, out var none, out var empty ) && none == 0 && empty == "", "equipment store: a new account has nothing saved" );
		check( DrnEquipmentStore.TryCommit( account, 0, "armor=vest;wear=80", out var first ) && first == 1, "equipment store: the first save is revision 1" );
		check( DrnEquipmentStore.TryRead( account, out var revision, out var payload ) && revision == 1 && payload == "armor=vest;wear=80", "equipment store: it reads back" );
		check( !DrnEquipmentStore.TryCommit( account, 0, "armor=none", out _ ), "equipment store: a stale save is refused" );
		check( DrnEquipmentStore.TryRead( account, out _, out payload ) && payload == "armor=vest;wear=80", "equipment store: the refused save changed nothing" );
		check( DrnLayoutStore.TryRead( account, out var layout, out var layoutPayload ) && layout == 0 && layoutPayload == "", "equipment store: gear never lands in the hotbar files" );
		check( DrnEquipmentStore.TryRead( account + 1, out var other, out _ ) && other == 0, "equipment store: another account sees nothing" );
		(Application.IsDedicatedServer, data.AllowDirectories) = (dedicated, directories);
		data.OnWrite = write;
		data.OpenRow = row;
	}

	private sealed class Row( Action<byte[]> closed ) : MemoryStream
	{
		protected override void Dispose( bool disposing )
		{
			if ( disposing && CanRead ) closed( ToArray() );
			base.Dispose( disposing );
		}
	}
}
