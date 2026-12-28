using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Staff sanctions for other screens (the scoreboard's staff desk, the staff page): ask whether you hold a sanction and
/// open the dialog that issues it. The host checks the capability, the rank order and the limits again and writes
/// the audit; this only asks the staff member for a reason and a length.
/// <code>
/// if ( DrnStaffSanctions.Can( DrnSanctionKind.Kick ) )
///     DrnStaffSanctions.Open( button, connection.Id.ToString(), connection.DisplayName, DrnSanctionKind.Kick );
/// </code>
/// </summary>
public static class DrnStaffSanctions
{
	/// <summary>True when the host granted you this sanction (from the cached staff access, refreshed every 30 s or on change).</summary>
	public static bool Can( DrnSanctionKind kind ) => DrnStaffAdminAccess.Has( DrnStaffCapability.ForSanction( kind ) );

	/// <param name="source">The button or page asking; the dialog closes if it goes away.</param>
	/// <param name="target">A connection id (online player) or a SteamID64 (online or not; mute and ban only when offline).</param>
	/// <param name="name">Shown in the dialog; may be empty for an unknown account.</param>
	/// <param name="kind">The sanction the staff member is reviewing.</param>
	/// <param name="done">Runs once with the host's answer (ok, message), or not at all if the dialog is cancelled.</param>
	public static void Open( Panel source, string target, string name, DrnSanctionKind kind, Action<bool, string> done = null ) =>
		DrnStaffSanctionDialog.Open( source, target, name, kind, done );
}

/// <summary>
/// The sanction dialog: a card over a scrim with the question, a short note on what happens, length chips (mute and
/// ban), a reason field and Cancel + the action. A refusal stays in the dialog under the reason so it can be fixed.
/// </summary>
internal sealed class DrnStaffSanctionDialog : DrnOverlayHost
{
	private readonly List<Panel> buttons = new();
	private int highlighted = -1;
	private string target, reason = "", length;
	private DrnSanctionKind kind;
	private DrnField field;
	private DrnTabs lengths;
	private DrnButton send;
	private Label error;
	private bool waiting;
	private bool sample;
	private int accessRevision;
	private Connection viewer;
	private Guid viewerId;
	private long viewerAccount;
	private GameManager manager;

	private bool CurrentReview()
	{
		if ( !Source.IsValid() || Source.IsDeleting || !Source.IsVisible || sample != DrnDevSession.Active ||
			!DrnStaffSanctions.Can( kind ) || accessRevision != DrnStaffAdminAccess.Revision ) return false;
		return sample || (viewer is { IsActive: true } && ReferenceEquals( viewer, Connection.Local ) &&
			viewer.Id == viewerId && viewer.SteamId.Value == viewerAccount &&
			ReferenceEquals( manager, GameManager.Current ) && CityOverlay.HasLiveRecipient( manager, viewerId ));
	}

	private Guid targetId;
	private Connection targetPeer;
	private long targetAccount;

	private bool BindTarget()
	{
		sample = DrnDevSession.Active;
		if ( sample ) return true;
		// Lookup may supply a stable account even for an offline mute or ban.
		if ( !Guid.TryParse( target, out targetId ) ) return long.TryParse( target, out var account ) && account > 0;
		if ( targetId == Guid.Empty || Connection.Find( targetId ) is not { IsActive: true } peer ) return false;
		targetPeer = peer;
		targetAccount = peer.SteamId.Value;
		return true;
	}

	private bool CurrentTarget() => sample == DrnDevSession.Active && (targetId == Guid.Empty ||
		(targetPeer is { IsActive: true } && ReferenceEquals( targetPeer, Connection.Find( targetId ) ) &&
		 targetPeer.SteamId.Value == targetAccount));
	private Action<bool, string> done;

	private DrnStaffSanctionDialog() => AddClass( "drn-scrim" );

	private static readonly DrnTabs.Tab[] MuteLengths =
		[new( "15", "15 min" ), new( "60", "1 hour" ), new( "1440", "1 day" ), new( "10080", "7 days" )];

	private static readonly DrnTabs.Tab[] BanLengths =
		[new( "60", "1 hour" ), new( "1440", "1 day" ), new( "10080", "7 days" ), new( "43200", "30 days" ), new( "0", "Permanent" )];

	internal static DrnStaffSanctionDialog Open( Panel source, string target, string name, DrnSanctionKind kind, Action<bool, string> done )
	{
		if ( !DrnStaffSanctions.Can( kind ) ) return null;
		var local = Connection.Local;
		var dialog = new DrnStaffSanctionDialog
		{
			target = target ?? "", kind = kind, done = done,
			accessRevision = DrnStaffAdminAccess.Revision, viewer = local,
			viewerId = local?.Id ?? Guid.Empty, viewerAccount = local?.SteamId.Value ?? 0,
			manager = GameManager.Current
		};
		if ( !dialog.BindTarget() || !dialog.Attach( source ) ) { dialog.Delete(); return null; }
		var who = string.IsNullOrEmpty( name ) ? target : name;

		var card = dialog.Add.Panel( "drn-card drn-dialog drn-staff-sanction" );
		var head = card.Add.Panel( "drn-dialog-head" );
		var harsh = kind is DrnSanctionKind.Kick or DrnSanctionKind.Ban;
		AddIcon( head, Icon( kind ), harsh ? "drn-icon drn-danger-text" : "drn-icon drn-warning-text" );
		AddText( head, kind switch
		{
			DrnSanctionKind.Warn => $"Warn {who}?",
			DrnSanctionKind.Mute => $"Mute {who}?",
			DrnSanctionKind.Kick => $"Kick {who}?",
			_ => $"Ban {who}?"
		}, "drn-heading" );
		AddText( card, kind switch
		{
			DrnSanctionKind.Warn => "They see your reason on screen. It stays in their record.",
			DrnSanctionKind.Mute => "Their text and voice chat are blocked until it ends or staff lift it.",
			DrnSanctionKind.Kick => "They leave the server now and can join again.",
			_ => "They leave the server now and can't join until it ends or staff lift it."
		}, "drn-text drn-muted" );

		var options = kind switch { DrnSanctionKind.Mute => MuteLengths, DrnSanctionKind.Ban => BanLengths, _ => null };
		if ( options != null )
		{
			dialog.length = options[1].Id;
			AddText( card, "Length", "drn-label" );
			dialog.lengths = card.AddChild<DrnTabs>();
			dialog.lengths.Chips = true;
			dialog.lengths.Items = options;
			dialog.lengths.Selected = dialog.length;
			dialog.lengths.Changed = id => { dialog.length = id; dialog.lengths.Selected = id; dialog.lengths.StateHasChanged(); };
		}

		dialog.field = card.AddChild<DrnField>();
		dialog.field.Label = "Reason";
		dialog.field.Placeholder = "What they did, in a few words";
		dialog.field.MaxLength = 200;
		dialog.field.Value = "";
		dialog.field.Changed = v => { dialog.reason = v ?? ""; dialog.Sync(); };

		dialog.error = AddText( card, "", "drn-caption drn-danger-text" );
		dialog.error.Style.Display = DisplayMode.None;

		var actions = card.Add.Panel( "drn-actions" );
		var cancel = actions.AddChild<DrnButton>();
		cancel.Text = "Cancel";
		cancel.Variant = DrnButton.Kind.Ghost;
		cancel.Pressed = dialog.Cancel;
		dialog.send = actions.AddChild<DrnButton>();
		dialog.send.Text = kind switch { DrnSanctionKind.Warn => "Warn", DrnSanctionKind.Mute => "Mute", DrnSanctionKind.Kick => "Kick", _ => "Ban" };
		dialog.send.Icon = Icon( kind );
		dialog.send.Variant = harsh ? DrnButton.Kind.Danger : DrnButton.Kind.Primary;
		dialog.send.Pressed = dialog.Send;
		dialog.buttons.Add( cancel );
		dialog.buttons.Add( dialog.send );
		dialog.Sync();
		// Starts on Cancel: a stray Enter or Use never sanctions anyone.
		dialog.highlighted = 0;
		cancel.SetClass( "highlight", true );
		return dialog;
	}

	private static string Icon( DrnSanctionKind kind ) => kind switch
	{
		DrnSanctionKind.Warn => "warning",
		DrnSanctionKind.Mute => "volume_off",
		DrnSanctionKind.Kick => "logout",
		_ => "gavel"
	};

	private void Sync()
	{
		if ( send == null ) return;
		send.Disabled = waiting || reason.Trim().Length < 3;
		send.StateHasChanged();
	}

	private void Send()
	{
		if ( waiting || reason.Trim().Length < 3 || !this.IsValid() || IsDeleting ) return;
		if ( !CurrentReview() || !CurrentTarget() ) { Close(); return; }
		waiting = true;
		Sync();
		var minutes = int.TryParse( length, out var m ) ? m : 0;
		var json = JsonSerializer.Serialize( new DrnSanctionRequest( kind, minutes, reason.Trim() ) );
		DrnStaffAdminLink.Send( DrnStaffOp.Sanction, r =>
		{
			waiting = false;
			if ( !this.IsValid() || IsDeleting ) return;
			if ( !CurrentReview() || (!r.Ok && !CurrentTarget()) ) { Close(); return; }
			if ( r.Ok )
			{
				var callback = done;
				done = null;
				Close();
				callback?.Invoke( true, r.Message );
				return;
			}
			error.Text = r.Message.Length > 0 ? r.Message : "The server refused this.";
			error.Style.Display = DisplayMode.Flex;
			Sync();
		}, target, json );
	}

	public override void Tick()
	{
		base.Tick();
		DrnStaffAdminLink.Pump();
		if ( !this.IsValid() || IsDeleting ) return;
		// A successful kick can disconnect the target before its acknowledgement arrives.
		if ( !CurrentReview() || (!waiting && !CurrentTarget()) ) { Close(); return; }
		// Only buttons take pad/keyboard navigation; typing in the reason field keeps Enter for the field.
		if ( InputFocus.Current is not TextEntry ) highlighted = Navigate( buttons, highlighted, b => { if ( b is DrnButton button && !button.Disabled ) button.Pressed?.Invoke(); } );
	}
}
