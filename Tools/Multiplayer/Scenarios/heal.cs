// Server: give one player full health again, so later scenarios do not start from a hurt one.
var found = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value == long.Parse( "@ACCOUNT@" ) );
if ( found is null ) return "no player";
found.Health = found.MaxHealth;
await Task.Delay( 100 );
return $"health {found.Health}";
