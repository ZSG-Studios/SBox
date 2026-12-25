using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

var root = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().First( a => a.Key == "DrnRoot" ).Value;
var count = 0;
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( $"R-49: {label}" ); count++; }
string Read( string path ) => File.ReadAllText( Path.Combine( root, path ) ).Replace( "\r\n", "\n" );

IEnumerable<JsonElement> Components( JsonElement node )
{
	if ( node.TryGetProperty( "Components", out var parts ) )
		foreach ( var part in parts.EnumerateArray() ) yield return part;
	if ( node.TryGetProperty( "Children", out var children ) )
		foreach ( var child in children.EnumerateArray() )
			foreach ( var part in Components( child ) ) yield return part;
}

return GuardedRunner.Run( () =>
{
	var jobs = Read( "Code/Roleplay/Core/Server/CityJobs.Server.cs" );
	foreach ( var (file, type) in new[] { ("handcuffs", "DrnHandcuffsWeapon"), ("baton", "DrnBatonWeapon") } )
	{
		var path = $"weapons/police/{file}.prefab";
		Check( jobs.Contains( $"\"{path}\"" ), $"the police job names {path}" );
		using var prefab = JsonDocument.Parse( Read( "Assets/" + path ).TrimStart( '\uFEFF' ) );
		var weapon = Components( prefab.RootElement.GetProperty( "RootObject" ) )
			.Single( c => c.GetProperty( "__type" ).GetString() == type );
		Check( weapon.GetProperty( "Damage" ).GetDouble() == 0, $"the {file} prefab deals no damage" );
	}

	// Damage can only come from the two attacks: the base has no second one, and neither weapon adds it.
	var melee = Read( "Code/Game/Weapon/MeleeWeapon/MeleeWeapon.cs" );
	var weapons = Read( "Code/Roleplay/Modules/Law/Shared/DrnPoliceWeapons.cs" );
	Check( melee.Contains( "public override bool CanSecondaryAttack() => false;" ) && !weapons.Contains( "SecondaryAttack" ), "no second attack" );

	// A weapon's request is the ordinary government action, and that action runs the rules ServerRows tests.
	var request = Read( "Code/Roleplay/Modules/Law/Shared/GameManager.Police.cs" );
	Check( request.Contains( "Current?.SendGovernmentAction( (byte)action, target," ), "the weapon request is a government action" );
	var send = Read( "Code/Roleplay/Modules/Law/Shared/GameManager.Government.cs" );
	Check( Regex.IsMatch( send, @"private void SendGovernmentAction\([^\n]*\n\t\{\n#if SERVER\n(\t\tusing var screen = ScreenReplies\(\);\n)?\t\tHandleGovernmentAction\( Rpc\.Caller, action, target," ), "the host handles it for its sender" );
	var host = Read( "Code/Roleplay/Modules/Law/Server/GameManager.Government.Server.cs" );
	Check( host.Contains( "case DrnGovernmentAction.Stun:\n\t\t\t\treturn StunPlayer( caller, target, now, out message );" ), "Stun runs StunPlayer" );
	Check( host.Contains( "case DrnGovernmentAction.Arrest:\n\t\t\t{\n\t\t\t\tvar police = IsPoliceOnDuty( caller );" ), "Arrest starts with the duty check" );

	Console.WriteLine( $"PoliceEquipment passed {count} checks" );
} );
