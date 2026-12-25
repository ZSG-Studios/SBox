namespace DarkRPNext;

internal sealed partial class DrnPropStaff
{
	private const float Reach = 8192f;

	private static GameObject Aimed( Connection caller, Scene scene )
	{
		if ( Player.FindForConnection( caller ) is not { } pawn || !pawn.IsValid() ) return null;
		var eye = pawn.EyeTransform;
		var tr = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * Reach ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		return tr.Hit && tr.GameObject.IsValid() ? tr.GameObject : null;
	}
}
