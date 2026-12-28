using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Keep conditional client API calls in C# so dedicated builds honor the SERVER boundary.
public partial class DrnMenuShell : CityOverlay
{

	static partial void CheckOpeningWheel( ref bool moved )
	{
#if !SERVER
		moved = Input.MouseWheel.y != 0;
#endif
	}

	private static string GuideTitle( string suffix, string english )
	{
		var key = "drn.cityguide." + suffix;
		var phrase = Game.Language?.GetPhrase( key );
		// Older guide text names F6 for private replies. Show the player's own keys instead.
		return PrivateReplies.WithReplyKeys( string.IsNullOrWhiteSpace( phrase ) || phrase == key ? english : phrase );
	}

	// Local presentation only. Never request a profile or retain identity between visits.
	private (string Name, int? Health, int? Online, string Avatar, string JobTitle, (long? Wallet, long? Gross, int? IntervalSeconds) Economy) HomeStats()
	{
#if !SERVER
		if ( atHome && visit?.IsCurrent( Scene ) == true && Connection.Local is { } local )
		{
			var actor = Player.FindLocalPlayer();
			// Let the owner retire an already bound snapshot even during a gap between pawns.
			var economy = GameManager.LocalHudEconomy;
			var ownedPawn = actor.IsValid() && actor.Active && actor.Scene == Scene &&
				ReferenceEquals( actor.Network.Owner, local );
			int? health = ownedPawn ? (int)MathF.Ceiling( actor.Health ) : null;
			return (local.DisplayName, health, Connection.All.Count( person => person.IsActive && !person.IsHost ),
				local.SteamId.Value > 0 ? $"avatar:{local.SteamId}" : null,
				// Right after a job change the title can be briefly null; the public label is already current.
				GameManager.LocalJobTitle ?? (ownedPawn && actor.PlayerData.IsValid() ? actor.PlayerData.PublicJobLabel : null),
				ownedPawn && actor.GameObject.IsValid() && !actor.GameObject.IsDestroyed ? economy : default);
		}
#endif
		return default;
	}

	// Home uses the same account-scoped display choices as the player HUD.
	private DrnHudChoices.Option HomeVisibility =>
		(atHome && visit?.IsCurrent( Scene ) == true ? DrnHudChoices.Current?.Display : null) ??
		(DrnHudChoices.Option.HideWallet | DrnHudChoices.Option.HideSalary);

	private (long? Wallet, long? Gross, int? IntervalSeconds) HomeAmounts(
		(long? Wallet, long? Gross, int? IntervalSeconds) amounts )
	{
		var display = HomeVisibility;
		if ( (display & DrnHudChoices.Option.HideWallet) != 0 ) amounts.Wallet = null;
		if ( (display & DrnHudChoices.Option.HideSalary) != 0 )
		{
			amounts.Gross = null;
			amounts.IntervalSeconds = null;
		}
		return amounts;
	}

	// The rail renders only the profile. Health, roster and economy belong to the mounted pages.
	private int RailProfileHash()
	{
#if !SERVER
		if ( atHome && workspaceVisit == null && visit?.IsCurrent( Scene ) == true && Connection.Local is { } local )
		{
			var actor = Player.FindLocalPlayer();
			var title = GameManager.LocalJobTitle;
			if ( title == null && actor.IsValid() && actor.Active && actor.Scene == Scene &&
				ReferenceEquals( actor.Network.Owner, local ) && actor.PlayerData.IsValid() )
				title = actor.PlayerData.PublicJobLabel;
			return HashCode.Combine( local.DisplayName, local.SteamId.Value, title );
		}
#endif
		return 0;
	}

	// The rail card always names the player: the visit snapshot first, then the local connection.
	private static string ProfileName( string snapshot )
	{
		if ( !string.IsNullOrWhiteSpace( snapshot ) ) return snapshot;
		var local = Connection.Local?.DisplayName;
		return string.IsNullOrWhiteSpace( local ) ? "Player" : local;
	}

	private static string ProfileInitial( string name ) =>
		string.IsNullOrWhiteSpace( name ) ? "?" : char.ToUpperInvariant( name.Trim()[0] ).ToString();

	private bool ShowProfileName => atHome && homeTiles[9].IsValid() &&
		(InputFocus.Next ?? InputFocus.Current) == homeTiles[9];

	// Only what the shell markup (DrnMenuShell.razor) reads: the rail, the profile card, Settings and the page host.
	// Pages render themselves; old topic state no longer redraws the shell.
	protected override int BuildHash() =>
		HashCode.Combine(
			HashCode.Combine( topic, atHome, Page, visit, workspaceVisit, helpEpoch, editingColors ),
			HashCode.Combine( RailProfileHash(), ShowProfileName, DrnTheme.Revision, shell, homeTrail, controlsRevision ),
			HashCode.Combine( HashCode.Combine( BusinessRailShown, GameManager.MenuSystemsOff ), AddonRevision, Math.Clamp( DrnComms.Unread, 0, 100 ), Game.Language?.SelectedCode, Input.UsingController ) );

#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif

	private void OpenBallot( TopicVisit ballot )
	{
		if ( ballot == null || ballot != visit ) return;
		var button = ballot.BallotButton;
		if ( !button.IsValid() || button.IsDeleting || !button.AncestorsAndSelf.Contains( Panel ) || LeavingFocus( button ) ) return;
		if ( TakeTopicAction( ballot, Voting ) ) GameManager.OpenBallot();
	}

#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif

#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#else
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif
#if !SERVER
#endif

	private void OpenPersonalDestination( TopicVisit source, bool garage, bool fromHome )
	{
#if !SERVER
		if ( !source.IsCurrent( Scene ) )
			return;
		if ( !fromHome && !garage && !CanLeaveNameReview() ) return;
		var actor = Player.FindLocalPlayer();
		if ( !garage && (!actor.IsValid() || !actor.Active || !(actor.Health > 0) || !actor.PlayerData.IsValid() ||
			!ReferenceEquals( actor.Network.Owner, Connection.Local ) || !ReferenceEquals( actor.PlayerData.Network.Owner, Connection.Local )) )
			return;

		var location = fromHome ? Location : Location with { ReportTrip = reportReturn };
		if ( !TakeTopicAction( source, fromHome ? Jobs : topic ) || !source.IsCurrent( Game.ActiveScene ) ) return;
		if ( garage ) SwitchToPage( "garage" );
		else DrnAppearanceCard.TryOpen();
#endif
	}
}
