// dotnet entry for CheckDowntown.ps1. Runs the Inspection contract's Downtown checks (Contracts/Inspection/DowntownChecks.cs); each throws on a failure.
DowntownChecks.Run();
DowntownChecks.TrySurvey();
DowntownChecks.MountedModels();
System.Console.WriteLine( "Downtown passed" );
