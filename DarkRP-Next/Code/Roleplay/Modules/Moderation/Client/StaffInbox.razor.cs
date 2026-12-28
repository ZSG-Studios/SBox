using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Session-local staff updates. Only the explicitly opened composer shows their contents.</summary>
public sealed partial class StaffInbox : PanelComponent, Component.ISceneStage
{
	internal sealed record UpdateText( int Sequence, string Text, double Expires );
	private readonly List<UpdateText> entries = [];
	internal CityOverlay.Audience Recipient { get; private set; }
	internal StaffComposer Composer { get; set; }
	internal IReadOnlyList<UpdateText> Entries => entries;
	internal int Revision { get; private set; }
	private long recipientAccount;
	private bool retired;
	partial void HideBadge();
	partial void PlaceBadge( bool obscured );

	private bool Pending => IsCurrent() && entries.Count > 0 && Composer == null;
	private int PendingCount => entries.Count;

	internal static StaffInbox GetOrCreate( GameManager owner )
	{
		var scene = Game.ActiveScene;
		if ( Connection.Local is not { } local || !CityOverlay.HasLiveRecipient( owner, local.Id ) ) return null;

		var recipient = new CityOverlay.Audience( owner, local, local.Id );
		var account = local.SteamId.Value;
		// Retiring an old inbox can synchronously withdraw its composer and change the active account.
		bool SameRecipient() => ReferenceEquals( scene, Game.ActiveScene ) && recipient.IsCurrent && local.SteamId.Value == account;
		foreach ( var inbox in scene.GetAllComponents<StaffInbox>().ToArray() )
		{
			if ( inbox.IsCurrent() )
			{
				inbox.Prune();
				return inbox;
			}
			inbox.Clear();
			if ( !SameRecipient() ) return null;
		}

		if ( !SameRecipient() ) return null;
		var obj = new GameObject( true, "Staff updates" )
		{
			Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked
		};
		obj.AddComponent<ScreenPanel>().ZIndex = 240;
		var result = obj.AddComponent<StaffInbox>();
		if ( !SameRecipient() )
		{
			obj.Destroy();
			return null;
		}
		result.recipientAccount = account;
		result.Recipient = recipient;
		return result;
	}

	internal static void Receive( GameManager owner, string text )
	{
		if ( !StaffText.Delivery( text ) ) return;
		var inbox = GetOrCreate( owner );
		if ( inbox == null ) return;
		if ( inbox.entries.Count == 3 ) inbox.entries.RemoveAt( 2 );
		inbox.Revision++;
		inbox.entries.Insert( 0, new( inbox.Revision, text, RealTime.NowDouble + 60 ) );
	}

	internal bool IsCurrent()
	{
		if ( retired || Recipient == null ) return false;
		if ( Scene == Game.ActiveScene && Recipient.IsCurrent && Recipient.Local.SteamId.Value == recipientAccount ) return true;

		// A render can see a temporary loss before the next stage withdraws the composer.
		retired = true;
		HideBadge();
		entries.Clear();
		Revision++;
		return false;
	}

	private void Prune()
	{
		var now = RealTime.NowDouble;
		while ( entries.Count > 0 && now >= entries[^1].Expires )
		{
			entries.RemoveAt( entries.Count - 1 );
			Revision++;
		}
	}

	void Component.ISceneStage.Start()
	{
		if ( !IsCurrent() ) { Clear(); return; }
		Prune();
		if ( entries.Count == 0 && !Composer.IsValid() ) Clear();
		else if ( entries.Count == 0 || Composer != null ) HideBadge();
#if SANDBOX && !SERVER
		else if ( !Panel.IsValid() || Panel.IsDeleting ) HideBadge();
		else
		{
			// Use the measured stack edges, including the HUD margin.
			// Both stack rectangles are in screen pixels. Convert once for this panel.
			var scale = Panel.ScaleFromScreen;
			if ( !float.IsFinite( scale ) || scale <= 0f || Screen.Height <= 0f )
			{
				Panel.SetClass( "stack-full", true );
				PlaceBadge( true );
				return;
			}

			var bottom = 0f;
			var notices = Notices.Current;
			if ( notices.IsValid() && notices.Active && notices.Panel.IsValid() &&
				notices.Panel.HasChildren && Hud.IsVisible( HudElement.Notices ) )
				bottom = notices.Panel.Box.Rect.Bottom;

			// Feed.hide fades over 0.2s. Keep its measured space until the last visible frame.
			var feed = Scene.Get<Sandbox.Feed>();
			if ( feed.IsValid() && feed.Active && feed.Panel.IsValid() &&
				feed.Panel.HasChildren && (Hud.IsVisible( HudElement.KillFeed ) || feed.Panel.Opacity > 0f) )
				bottom = MathF.Max( bottom, feed.Panel.Box.Rect.Bottom );

			var height = Screen.Height * scale;
			var previewBottom = height * 0.12f + 100f;
			var top = MathF.Max( previewBottom, bottom * scale ) + 8f;
			Panel.Style.Top = Length.Pixels( top );
			// Only presentation is suppressed. Reports can still open the same live inbox.
			var obscured = top + Panel.Box.Rect.Height * scale > height;
			Panel.SetClass( "stack-full", obscured );
			PlaceBadge( obscured );
		}
#endif
	}

	internal void Clear()
	{
		if ( Recipient == null ) return;
		Release();
		GameObject.Destroy();
	}

	private void Release()
	{
		Recipient = null;
		HideBadge();
		entries.Clear();
		// A replacement session may open before the old composer's next frame.
		var form = Composer;
		Composer = null;
		if ( form.IsValid() ) form.Withdraw();
	}

	protected override void OnDestroy()
	{
		Release();
		base.OnDestroy();
	}

	protected override int BuildHash() => Pending ? System.HashCode.Combine( true, DrnTheme.Revision, Revision ) : 0;
}

