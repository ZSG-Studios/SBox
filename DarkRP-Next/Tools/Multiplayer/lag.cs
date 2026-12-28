// Set the engine's simulated latency (ms, one way, on what this process sends) and packet loss (%, unreliable only).
var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var networking = typeof( Sandbox.Networking );
networking.GetProperty( "FakeLag", flags ).SetValue( null, int.Parse( "@LAG@" ) );
networking.GetProperty( "FakePacketLoss", flags ).SetValue( null, int.Parse( "@LOSS@" ) );
return $"lag {networking.GetProperty( "FakeLag", flags ).GetValue( null )} ms, loss {networking.GetProperty( "FakePacketLoss", flags ).GetValue( null )}%";
