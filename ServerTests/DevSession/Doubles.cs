// Engine doubles for DrnDevSession.cs.
[AttributeUsage( AttributeTargets.Property )]
public sealed class ConVarAttribute( string name ) : Attribute
{
	public string Name { get; } = name;
	public string Help { get; set; }
}

public static class Application
{
	public static bool IsEditor { get; set; }
	public static bool IsDedicatedServer { get; set; }
	public static bool IsFocused { get; set; }
}

public static class Networking
{
	public static bool IsHost { get; set; }
}
