/// <summary>What a player wants to do to a build. An owner may do more to what others joined to it by hand
/// than with a tool, and nothing extra when joining something themselves.</summary>
public enum SafeguardTouch
{
	/// <summary>Weld, rope or attach something to it. The strictest.</summary>
	Join,
	/// <summary>Grab, freeze, unfreeze or carry it.</summary>
	Grab,
	/// <summary>Use a tool on it.</summary>
	Tool,
	/// <summary>Remove it, or strip its welds and ropes.</summary>
	Undo
}
