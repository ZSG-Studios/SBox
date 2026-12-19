namespace DarkRPNext;

/// <summary>
/// Who may create building blocks: an active session, the Building module on, and Sandbox's own
/// <see cref="BuilderPolicy.CanBuild"/> (its convar and permission). Kept here so the DarkRP rule does not
/// depend on an edit inside Sandbox's BuilderPolicy.
/// </summary>
internal static class BuildPermission
{
	internal static bool CanBuild( Connection actor ) =>
		actor is not null && PropProtection.Active( actor ) && RpConfig.EnsureLoaded()
		&& RpConfig.Current.Enabled( "Building" ) && BuilderPolicy.CanBuild( actor );
}
