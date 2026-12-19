using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The Property page's Access tab (U4-11): every property the player owns on this map with who holds Use or
/// Lock, a Remove per holder and a Share form (online player plus rights). Server APIs' RequestMyPropertyAccess and
/// RequestPropertyAccessChange; the host checks ownership, the sharing policy and that a new grantee is online.
/// One change goes at a time (the host takes two requests a second); the list is read again after the last one.</summary>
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
	private readonly Queue<(string Property, long Account, DrnAccessRight Right, bool Allow)> changes = new();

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
		if ( accessLoad is AccessLoad.NotRead or AccessLoad.Error ) ReadAccess( false );
	}

	private void ReadAccess( bool quiet )
	{
		SubscribeAccess( true );
		if ( ForcedAccess() ) return;
		if ( !quiet ) accessLoad = AccessLoad.Loading;
		accessToken = Guid.NewGuid();
		sinceAccess = 0;
		GameManager.RequestMyPropertyAccess( accessToken );
		AccessChanged();
	}

	private void ReceiveAccess( Guid token, DrnPropertyAccessStatus status, IReadOnlyList<DrnPropertyAccess> rows )
	{
		if ( token != accessToken ) return;
		accessToken = Guid.Empty;
		accessStatus = status;
		if ( status == DrnPropertyAccessStatus.Ok )
		{
			access = rows ?? Array.Empty<DrnPropertyAccess>();
			accessLoad = AccessLoad.Ready;
			if ( shareFor is not null && access.All( p => p.Property != shareFor ) ) shareFor = null;
		}
		else if ( status == DrnPropertyAccessStatus.Busy && accessLoad == AccessLoad.Ready )
		{
			// A quiet re-read that came too soon: try once more shortly, keep what is shown.
			_ = ReadAccessSoon();
		}
		else accessLoad = AccessLoad.Error;
		AccessChanged();
	}

	private async Task ReadAccessSoon()
	{
		await GameTask.DelaySeconds( AccessPace );
		if ( !IsValid || IsDeleting || accessToken != Guid.Empty ) return;
		ReadAccess( true );
	}

	private void TickAccess()
	{
		if ( accessToken != Guid.Empty && sinceAccess > AccessTimeout )
		{
			accessToken = Guid.Empty;
			if ( accessLoad == AccessLoad.Loading ) { accessLoad = AccessLoad.Error; accessStatus = DrnPropertyAccessStatus.Ok; }
			AccessChanged();
		}
		if ( changeToken != Guid.Empty && sinceChange > AccessTimeout )
		{
			changeToken = Guid.Empty;
			changes.Clear();
			SetAccessNote( accessNoteFor, "The server didn't answer. Check the list and try again.", true );
			ReadAccess( true );
		}
	}

	// ---- changes ----

	private bool ChangeBusy => changeToken != Guid.Empty || changes.Count > 0;

	private void QueueChanges( string property, long account, IEnumerable<DrnAccessRight> rights, bool allow )
	{
		if ( ChangeBusy ) return;
		foreach ( var right in rights ) changes.Enqueue( (property, account, right, allow) );
		accessNoteFor = property;
		accessNote = null;
		SendNextChange();
	}

	private void SendNextChange()
	{
		if ( !changes.TryDequeue( out var next ) )
		{
			_ = ReadAccessSoon();
			return;
		}
		changeToken = Guid.NewGuid();
		sinceChange = 0;
		GameManager.RequestPropertyAccessChange( next.Property, next.Account, next.Right, next.Allow, changeToken );
		AccessChanged();
	}

	private async Task SendNextChangeSoon()
	{
		await GameTask.DelaySeconds( AccessPace );
		if ( !IsValid || IsDeleting ) return;
		SendNextChange();
	}

	private void ReceiveAccessChange( Guid token, string property, long account, DrnPropertyAccessResult result )
	{
		if ( token != changeToken ) return;
		changeToken = Guid.Empty;
		if ( result == DrnPropertyAccessResult.Done )
		{
			if ( changes.Count > 0 ) { _ = SendNextChangeSoon(); AccessChanged(); return; }
			SetAccessNote( property, "Access updated.", false );
		}
		else
		{
			changes.Clear();
			SetAccessNote( property, ChangeText( result ), true );
		}
		confirmRemove = null;
		_ = ReadAccessSoon();
		AccessChanged();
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

	private void AskRemove( string property, long account )
	{
		confirmRemove = (property, account);
		AccessChanged();
	}

	private void CancelRemove()
	{
		confirmRemove = null;
		AccessChanged();
	}

	private void Remove( DrnPropertyAccess property, DrnAccessHolder holder )
	{
		var rights = new List<DrnAccessRight>();
		if ( holder.Use ) rights.Add( DrnAccessRight.Use );
		if ( holder.Lock ) rights.Add( DrnAccessRight.Lock );
		QueueChanges( property.Property, holder.Account, rights, false );
	}

	private bool Removing( string property, long account ) => confirmRemove is { } ask && ask.Property == property && ask.Account == account;

	// ---- share ----

	private void OpenShare( string property )
	{
		shareFor = property;
		sharePlayer = 0;
		var row = access.FirstOrDefault( p => p.Property == property );
		shareRights = row is { CanGrantUse: false } ? ShareLock : ShareUse;
		confirmRemove = null;
		AccessChanged();
	}

	private void CloseShare()
	{
		shareFor = null;
		sharePlayer = 0;
		AccessChanged();
	}

	private void ChooseSharePlayer( long account )
	{
		sharePlayer = account;
		AccessChanged();
	}

	private void ChooseShareRights( string id )
	{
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

	private void Share( DrnPropertyAccess property )
	{
		if ( !CanShare( property ) ) return;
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
		QueueChanges( property.Property, sharePlayer, wanted, true );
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
