using DarkRPNext;

public sealed partial class GameManager
{
	internal void ReleaseBusinessHooks()
	{
		cityAppointments?.Dispose();
		cityAppointments = null;
		dutyJobChanges?.Dispose();
		dutyJobChanges = null;
	}

	/// <summary>
	/// True when <paramref name="position"/> lies inside the site of a business where both the prop's owner and
	/// <paramref name="actor"/> belong (owner, appointed head, the Mayor for a city department, or a member), and the
	/// actor's role may build there (<see cref="DrnBusinessPermission.Build"/>; the rank-0 role always may).
	/// Nothing outside a placed site is ever allowed.
	/// </summary>
	internal bool BusinessInteriorAllows( long propOwner, Connection actor, Vector3 position )
	{
		if ( !float.IsFinite( position.x ) || !float.IsFinite( position.y ) || !float.IsFinite( position.z ) ) return false;
		if ( propOwner <= 0 || actor is null || !actor.IsActive || businessBook?.Loaded != true || !businessConfig.Current.Enabled ) return false;
		var account = actor.SteamId.Value;
		if ( account <= 0 || account == propOwner ) return false;
		var head = CityHead;
		foreach ( var record in businessBook.All )
		{
			if ( !businessBook.TryGetSite( record.Id, out var site ) || site.Radius <= 0 ) continue;
			var dx = position.x - site.X;
			var dy = position.y - site.Y;
			var dz = position.z - site.Z;
			if ( dx * dx + dy * dy + dz * dz > (double)site.Radius * site.Radius ) continue;
			if ( businessBook.RoleOf( record, propOwner, head ) is null ) continue;
			if ( businessBook.RoleOf( record, account, head ) is not { } role ) continue;
			if ( role.Rank == DrnBusinessRules.OwnerRank || DrnBusinessRules.Has( role.Permissions, DrnBusinessPermission.Build ) ) return true;
		}
		return false;
	}
}
