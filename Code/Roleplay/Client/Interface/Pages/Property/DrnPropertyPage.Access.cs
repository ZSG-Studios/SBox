using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The Property page's Access tab (U4-11): every property the player owns on this map with who holds Use or
/// Lock, a Remove per holder and a Share form (online player plus rights). Server APIs' RequestMyPropertyAccess and
/// RequestPropertyAccessChange; the host checks ownership, the sharing policy and that a new grantee is online.
/// Both rights use the same accepted list review, with separate paced request IDs.</summary>
public partial class DrnPropertyPage
{
	private const string AccessTab = "access";
	private const float AccessTimeout = 6f;
	/// <summary>Spacing between chained requests, just over the host's 0.5 s request interval.</summary>
	private const float AccessPace = 0.6f;
	private const string ShareUse = "use", ShareLock = "lock", ShareBoth = "both";

	private enum AccessLoad { NotRead, Loading, Ready, Error }

	private AccessLoad accessLoad = AccessLoad.NotRead;
	private DrnPropertyAccessStatus accessStatus = DrnPropertyAccessStatus.Ok;
	private IReadOnlyList<DrnPropertyAccess> access = Array.Empty<DrnPropertyAccess>();
	private Guid accessToken, changeToken;
	private RealTimeSince sinceAccess, sinceChange;
#if !SERVER
	private bool accessSubscribed;
#endif
	private int accessRevision;
	private CityOverlay.Audience accessAudience;
	private long accessAccount;
	private bool retriedAccess;
	private Guid accessReview;
	private sealed record AccessWrite( CityOverlay.Audience Audience, Guid Review, string Property, long Account, DrnAccessRight Right, bool Allow );
	private AccessWrite inFlight, queuedRight;
	private double? nextRightAt;
	private double? readAccessAt;
	private bool AccessActive => IsValid && !IsDeleting && IsVisible && tab == AccessTab;
	private bool AccessBound => AccessActive && accessAudience?.IsBound == true &&
		accessAudience.Local.SteamId.Value == accessAccount;

	private void RetireAccess()
	{
		accessAudience = null;
		accessToken = changeToken = Guid.Empty;
		readAccessAt = null;
		accessReview = Guid.Empty;
		ClearWrites();
		access = Array.Empty<DrnPropertyAccess>();
		accessLoad = AccessLoad.NotRead;
		shareFor = accessNoteFor = accessNote = null;
		sharePlayer = 0;
		confirmRemove = null;
		AccessChanged();
	}

	private string shareFor;
	private long sharePlayer;
	private string shareRights = ShareUse;
	private (string Property, long Account)? confirmRemove;
	private string accessNoteFor, accessNote;
	private bool accessNoteFailed;

	private void AccessChanged()
	{
		accessRevision++;
		StateHasChanged();
	}

	private void OpenAccess()
	{
		SubscribeAccess( true );
		if ( !AccessBound )
		{
			if ( accessAudience != null ) RetireAccess();
			if ( !AccessActive || Connection.Local is not { } local || !CityOverlay.HasSession( GameManager.Current, local.Id ) ) return;
			accessAudience = new( GameManager.Current, local, local.Id );
			accessAccount = local.SteamId.Value;
		}
		if ( accessLoad is AccessLoad.NotRead or AccessLoad.Error ) ReadAccess( false );
	}

	private void ReadAccess( bool quiet )
	{
		SubscribeAccess( true );
		if ( !AccessBound || changeToken != Guid.Empty ) return;
		readAccessAt = null;
		accessReview = Guid.Empty;
		ClearWrites();
		if ( ForcedAccess() ) return;
		if ( !quiet ) { retriedAccess = false; accessLoad = AccessLoad.Loading; }
		accessToken = Guid.NewGuid();
		sinceAccess = 0;
		GameManager.RequestMyPropertyAccess( accessToken );
		AccessChanged();
	}

	private void ReceiveAccess( Guid token, DrnPropertyAccessStatus status, IReadOnlyList<DrnPropertyAccess> rows )
	{
		if ( !AccessBound || token == Guid.Empty || token != accessToken ) return;
		accessToken = Guid.Empty;
		accessStatus = status;
		if ( status == DrnPropertyAccessStatus.Ok )
		{
			accessReview = token;
			// A replacement list may grant different rights to the same account.
			confirmRemove = null;
			access = rows ?? Array.Empty<DrnPropertyAccess>();
			accessLoad = AccessLoad.Ready;
			if ( shareFor is not null && access.All( p => p.Property != shareFor ) ) shareFor = null;
		}
		else if ( status == DrnPropertyAccessStatus.Busy && accessLoad == AccessLoad.Ready && !retriedAccess )
		{
			retriedAccess = true;
			// A quiet re-read that came too soon: try once more shortly, keep what is shown.
			readAccessAt = RealTime.NowDouble + AccessPace;
		}
		else accessLoad = AccessLoad.Error;
		AccessChanged();
	}

	private void TickAccess()
	{
		if ( !AccessBound )
		{
			if ( accessAudience != null ) RetireAccess();
			if ( AccessActive ) OpenAccess();
			return;
		}
		if ( readAccessAt is { } due && RealTime.NowDouble >= due ) ReadAccess( true );
		if ( accessToken != Guid.Empty && sinceAccess > AccessTimeout )
		{
			accessToken = Guid.Empty;
			accessLoad = AccessLoad.Error;
			accessStatus = DrnPropertyAccessStatus.Ok;
			AccessChanged();
		}
		if ( changeToken != Guid.Empty && sinceChange > AccessTimeout )
		{
			ClearWrites();
			SetAccessNote( accessNoteFor, "No answer. Check the refreshed list before trying again.", true );
			ReadAccess( true );
		}
		if ( nextRightAt is { } ready && RealTime.NowDouble >= ready )
		{
			var next = queuedRight;
			queuedRight = null;
			nextRightAt = null;
			if ( next != null && Reviewed( next ) ) SendRight( next );
		}
	}

	private bool ChangeBusy => changeToken != Guid.Empty || queuedRight != null || accessToken != Guid.Empty || readAccessAt.HasValue;

	private void ClearWrites()
	{
		changeToken = Guid.Empty;
		inFlight = queuedRight = null;
		nextRightAt = null;
	}

	private bool Reviewed( AccessWrite write ) => AccessBound && ReferenceEquals( accessAudience, write.Audience ) &&
		accessLoad == AccessLoad.Ready && accessReview != Guid.Empty && accessReview == write.Review;

	private void ChangeAccess( string property, long account, IReadOnlyList<DrnAccessRight> rights, bool allow )
	{
		if ( !AccessBound || ChangeBusy || accessReview == Guid.Empty || rights.Count == 0 ) return;
		accessNoteFor = property;
		accessNote = null;
		retriedAccess = false;
		var first = new AccessWrite( accessAudience, accessReview, property, account, rights[0], allow );
		// Capture before the call, which can reply synchronously in the editor.
		queuedRight = rights.Count > 1 ? first with { Right = rights[1] } : null;
		SendRight( first );
	}

	private void SendRight( AccessWrite write )
	{
		inFlight = write;
		changeToken = Guid.NewGuid();
		sinceChange = 0;
		GameManager.RequestPropertyAccessChange( write.Property, write.Account, write.Right, write.Allow, changeToken, write.Review );
		AccessChanged();
	}

	private void ReceiveAccessChange( Guid token, string property, long account, DrnPropertyAccessResult result )
	{
		if ( token == Guid.Empty || token != changeToken || inFlight is not { } sent || !Reviewed( sent ) ||
			property != sent.Property || account != sent.Account || sinceChange > AccessTimeout ) return;
		confirmRemove = null;
		var done = result == DrnPropertyAccessResult.Done;
		if ( done && queuedRight != null )
		{
			inFlight = null;
			changeToken = Guid.Empty;
			nextRightAt = RealTime.NowDouble + AccessPace;
			AccessChanged();
			return;
		}
		ClearWrites();
		readAccessAt = RealTime.NowDouble + AccessPace;
		SetAccessNote( property, done ? "Access updated." : ChangeText( result ), !done );
	}

	private static string ChangeText( DrnPropertyAccessResult result ) => result switch
	{
		DrnPropertyAccessResult.Busy => "Too fast. Try again in a moment.",
		DrnPropertyAccessResult.NotOwner => "You don't own this property any more.",
		DrnPropertyAccessResult.GrantsDisabled => "This server doesn't allow new grants of that right.",
		DrnPropertyAccessResult.RecipientOffline => "They need to be online to get new access.",
		DrnPropertyAccessResult.Invalid => "That player or property isn't valid.",
		DrnPropertyAccessResult.Unconfirmed => "The property changed. Check the list and try again.",
		_ => "Property access isn't available right now.",
	};

	private void SetAccessNote( string property, string text, bool failed )
	{
		accessNoteFor = property;
		accessNote = text;
		accessNoteFailed = failed;
		AccessChanged();
	}

	private string AccessNote( string property ) => accessNoteFor == property ? accessNote : null;

	private string AccessNoteClass() => accessNoteFailed ? "drn-caption drn-danger-text" : "drn-caption drn-muted";

	// ---- remove ----

	private void AskRemove( int version, DrnPropertyAccess place, DrnAccessHolder holder )
	{
		if ( !CurrentAccess( version, place ) || place.Holders?.Contains( holder ) != true ) return;
		confirmRemove = (place.Property, holder.Account);
		AccessChanged();
	}

	private void CancelRemove( int version, DrnPropertyAccess place, DrnAccessHolder holder )
	{
		if ( !CurrentAccess( version, place ) || !Removing( place.Property, holder.Account ) ) return;
		confirmRemove = null;
		AccessChanged();
	}

	private void Remove( int version, DrnPropertyAccess property, DrnAccessHolder holder )
	{
		if ( !CurrentAccess( version, property ) || !Removing( property.Property, holder.Account ) ||
			property.Holders?.Contains( holder ) != true || (!holder.Use && !holder.Lock) ) return;
		confirmRemove = null;
		var rights = new List<DrnAccessRight>();
		if ( holder.Use ) rights.Add( DrnAccessRight.Use );
		if ( holder.Lock ) rights.Add( DrnAccessRight.Lock );
		ChangeAccess( property.Property, holder.Account, rights, false );
	}

	private bool Removing( string property, long account ) => confirmRemove is { } ask && ask.Property == property && ask.Account == account;

	// ---- share ----

	// A retained callback must still belong to the rendered property and access draft.
	private bool CurrentAccess( int version, DrnPropertyAccess place ) =>
		AccessBound && accessLoad == AccessLoad.Ready &&
		!ChangeBusy && version == accessRevision && access.Any( row => ReferenceEquals( row, place ) );

	private bool CurrentShare( int version, DrnPropertyAccess place ) =>
		CurrentAccess( version, place ) && shareFor == place.Property;

	private void OpenShare( int version, DrnPropertyAccess place )
	{
		if ( !CurrentAccess( version, place ) || (!place.CanGrantUse && !place.CanGrantLock) ) return;
		shareFor = place.Property;
		sharePlayer = 0;
		shareRights = place.CanGrantUse ? ShareUse : ShareLock;
		confirmRemove = null;
		AccessChanged();
	}

	private void CloseShare( int version, DrnPropertyAccess place )
	{
		if ( !CurrentShare( version, place ) ) return;
		shareFor = null;
		sharePlayer = 0;
		AccessChanged();
	}

	private void ChooseSharePlayer( int version, DrnPropertyAccess place, long account )
	{
		if ( !CurrentShare( version, place ) || !SharePlayers( place ).Any( p => p.Account == account ) ) return;
		sharePlayer = account;
		AccessChanged();
	}

	private void ChooseShareRights( int version, DrnPropertyAccess place, string id )
	{
		if ( !CurrentShare( version, place ) || !ShareRightTabs( place ).Any( t => t.Id == id && !t.Disabled ) ) return;
		shareRights = id;
		AccessChanged();
	}

	/// <summary>Who can be picked: everyone else online, plus this property's online holders (to add the right they lack).</summary>
	private static List<(long Account, string Name)> SharePlayers( DrnPropertyAccess property )
	{
		var players = Connection.All.Where( c => c is { IsActive: true } && c != Connection.Local && (long)c.SteamId.Value != 0 )
			.Select( c => ((long)c.SteamId.Value, c.DisplayName) ).ToList();
		foreach ( var holder in property?.Holders ?? Array.Empty<DrnAccessHolder>() )
			if ( holder.Online && players.All( p => p.Item1 != holder.Account ) ) players.Add( (holder.Account, HolderTitle( holder )) );
		return players.OrderBy( p => p.Item2, StringComparer.OrdinalIgnoreCase ).ToList();
	}

	private static IReadOnlyList<DrnTabs.Tab> ShareRightTabs( DrnPropertyAccess property ) => new DrnTabs.Tab[]
	{
		new( ShareUse, "Use", "door_front", Disabled: !property.CanGrantUse ),
		new( ShareLock, "Lock", "lock", Disabled: !property.CanGrantLock ),
		new( ShareBoth, "Use and lock", "key", Disabled: !property.CanGrantUse || !property.CanGrantLock ),
	};

	private bool CanShare( DrnPropertyAccess property ) =>
		!ChangeBusy && sharePlayer != 0 && SharePlayers( property ).Any( p => p.Account == sharePlayer )
		&& ShareRightTabs( property ).Any( t => t.Id == shareRights && !t.Disabled );

	private void Share( int version, DrnPropertyAccess property )
	{
		if ( !CurrentShare( version, property ) || !CanShare( property ) ) return;
		var rights = shareRights switch
		{
			ShareLock => new[] { DrnAccessRight.Lock },
			ShareBoth => new[] { DrnAccessRight.Use, DrnAccessRight.Lock },
			_ => new[] { DrnAccessRight.Use },
		};
		// Skip rights they already hold, so the host only sees real changes.
		var holder = property.Holders?.FirstOrDefault( h => h.Account == sharePlayer );
		var wanted = rights.Where( r => holder is not { } h || (r == DrnAccessRight.Use ? !h.Use : !h.Lock) ).ToList();
		if ( wanted.Count == 0 )
		{
			SetAccessNote( property.Property, "They already have that access.", false );
			return;
		}
		ChangeAccess( property.Property, sharePlayer, wanted, true );
		shareFor = null;
		sharePlayer = 0;
	}

	// ---- text ----

	private static string HolderTitle( DrnAccessHolder holder ) =>
		string.IsNullOrWhiteSpace( holder.Name ) ? "Offline player" : holder.Name;

	private static string HolderDetail( DrnAccessHolder holder )
	{
		var rights = holder.Use && holder.Lock ? "Use and lock" : holder.Lock ? "Lock" : "Use";
		return holder.Online ? rights : $"{rights} · Offline";
	}

	private static string AccessSubtitle( DrnPropertyAccess property )
	{
		var count = property.Holders?.Count ?? 0;
		return count == 0 ? "Only you" : DrnFormat.Count( count, "person", "people" ) + " with access";
	}

	private string AccessErrorTitle() => accessStatus switch
	{
		DrnPropertyAccessStatus.Disabled => "Access lists are off on this server",
		DrnPropertyAccessStatus.Unavailable => "Property access isn't available",
		DrnPropertyAccessStatus.Busy => "Too many requests",
		_ => "Access couldn't load",
	};

	private string AccessErrorDetail() => accessStatus switch
	{
		DrnPropertyAccessStatus.Disabled => "Ask the server owner, or manage access at the door with your keys.",
		DrnPropertyAccessStatus.Unavailable => "Property isn't ready on this server yet.",
		DrnPropertyAccessStatus.Busy => "Wait a moment, then retry.",
		_ => "The server didn't answer.",
	};

	// ---- wiring ----

#if SERVER
	private void SubscribeAccess( bool on ) { }
#else
	private void SubscribeAccess( bool on )
	{
		if ( on == accessSubscribed ) return;
		accessSubscribed = on;
		if ( on )
		{
			GameManager.MyPropertyAccessReply += ReceiveAccess;
			GameManager.PropertyAccessChangeReply += ReceiveAccessChange;
		}
		else
		{
			GameManager.MyPropertyAccessReply -= ReceiveAccess;
			GameManager.PropertyAccessChangeReply -= ReceiveAccessChange;
		}
	}
#endif
}
