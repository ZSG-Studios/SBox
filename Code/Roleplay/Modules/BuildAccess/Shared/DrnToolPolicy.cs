namespace DarkRPNext;

/// <summary>Exact CLR mode names for Q and host admission. A match grants no build rights.</summary>
public static class DrnToolPolicy
{
	public static bool Allows( string typeName ) => typeName is
		"BuilderTool" or "DuplicatorTool" or "RemoverTool" or
		"ColourTool" or "MaterialTool" or "InflatorTool" or "WeldTool" or
		"BallSocketTool" or "NoCollideTool" or "ElasticTool" or "RopeTool" or
		"SliderTool" or "LightTool" or "ButtonTool" or "CameraTool";
}
