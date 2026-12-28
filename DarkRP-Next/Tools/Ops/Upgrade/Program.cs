// Runs DataFormatGuard.EnsureCurrent (the server's startup step for H1-09) on a data folder, as the dedicated host
// would before loading anything. Prints the log lines and one machine-readable result line.
//   --data <folder>   the data folder (FileSystem.Data root)
// Exit: 0 started (fresh, current or upgraded), 3 refused to start (backup failed, newer data, bad stamp).
using DarkRPNext;

string data = null;
for ( var i = 0; i < args.Length - 1; i++ ) if ( args[i] == "--data" ) data = args[i + 1];
if ( data is null ) { Console.Error.WriteLine( "usage: --data <folder>" ); return 2; }

FileSystem.Data = new DiskData( Path.GetFullPath( data ) );
static string Format() { try { return DataFormatGuard.ReadFormat().ToString(); } catch ( Exception ) { return "unreadable"; } }
var before = Format();
var started = DataFormatGuard.EnsureCurrent( line => Console.WriteLine( $"INFO  {line}" ), line => Console.WriteLine( $"ERROR {line}" ) );
var after = Format();
var backups = FileSystem.Data.DirectoryExists( DataFormatGuard.BackupRoot )
	? FileSystem.Data.FindDirectory( DataFormatGuard.BackupRoot, "*", false ).Count()
	: 0;
Console.WriteLine( $"guard: format {before} -> {after}; code format {DataFormatGuard.CurrentFormat}; started {started}; backups {backups}" );
return started ? 0 : 3;
