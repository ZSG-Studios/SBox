#if !SERVER
using System;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Compile into a client menu and call AddButtons once per fresh button list.</summary>
public static class GestureMenu
{
	/// <summary>Bind once per private menu. Supply a guard for the original view and language,
	/// and dispose when replacing or closing it. These controls never send chat.</summary>
	public static IDisposable AddAsideButtons( Action<string, Action> addButton, Action<string> showStatus,
		bool french, Func<bool> currentView )
	{
		var menu = new AsideMenu( showStatus, french, currentView );
		addButton( french ? "Vérifier les portées du chat" : "Check chat reach", menu.CheckReach );
		addButton( french ? "Vérifier la durée de réception" : "Check aside time remaining", () => menu.Window( Choice.Check ) );
		addButton( french ? "Accepter les apartés pendant une minute maximum" : "Allow asides for up to one minute",
			() => menu.Window( Choice.Minute ) );
		addButton( french ? "Accepter les apartés" : "Allow asides", () => menu.Window( Choice.Enable ) );
		addButton( french ? "Refuser les apartés" : "Decline asides", () => menu.Window( Choice.Disable ) );
		return menu;
	}

	private enum Choice { Check, Minute, Enable, Disable }

	private sealed class AsideMenu( Action<string> showStatus, bool french, Func<bool> currentView ) : IDisposable
	{
		private readonly Scene scene = Game.ActiveScene;
		private readonly string language = Game.Language?.SelectedCode;
		private readonly Connection player = Connection.Local;
		private readonly Guid session = Connection.Local?.Id ?? Guid.Empty;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private IDisposable request;
		private object revision;
		private bool disposed;

		private bool Current() => !disposed && currentView() && !disposed && Application.IsFocused && Networking.IsActive
			&& language == Game.Language?.SelectedCode && !Game.IsOnMenu
			&& scene.IsValid() && !scene.IsDestroyed && ReferenceEquals( scene, Game.ActiveScene )
			&& session != Guid.Empty && ReferenceEquals( player, Connection.Local ) && player.IsActive
			&& player.Id == session && player.SteamId.Value == account && ReferenceEquals( player, Connection.Find( session ) );

		private void Retire()
		{
			revision = null;
			request?.Dispose();
			request = null;
		}

		internal void CheckReach()
		{
			if ( !Current() ) return;
			Retire();
			var check = revision = new object();
			string Range( int value ) => value == 0 ? (french ? "désactivé" : "off") : value.ToString();
			void Display( int nearby, int whisper, int yell, int team )
			{
				if ( !Current() || !ReferenceEquals( check, revision ) ) return;
				revision = null;
				var group = team == 0 ? (french ? "tout le métier" : "job-wide") : team.ToString();
				showStatus( french
					? $"Portées en unités du monde • Proximité {nearby} • Chuchotement {Range( whisper )} • Cri {Range( yell )} • Équipe {group}"
					: $"Range in world units • Nearby {nearby} • Whisper {Range( whisper )} • Yell {Range( yell )} • Team {group}" );
			}
			AwaitReply( check, SocialActions.TryRequestChatReach( Display, out request ) );
		}

		internal void Window( Choice choice )
		{
			if ( !Current() ) return;
			Retire();
			var check = revision = new object();
			void Display( int seconds )
			{
				if ( !Current() || !ReferenceEquals( check, revision ) ) return;
				revision = null;
				showStatus( seconds switch
				{
					-2 => french ? "Réception indisponible." : "Reception unavailable.",
					-1 => french ? "Réception sans limite de temps." : "Reception has no deadline.",
					0 => french ? "Réception désactivée." : "Reception is off.",
					_ => french ? $"Au dernier contrôle, il restait {seconds} s." : $"{seconds} seconds left at last check."
				} );
			}
			AwaitReply( check, choice switch
			{
				Choice.Check => SocialActions.TryRequestAsideWindow( Display, out request ),
				Choice.Minute => SocialActions.TryAcceptAsidesForMinute( french, Display, out request ),
				Choice.Enable or Choice.Disable => SocialActions.TrySetAsideReception( choice == Choice.Enable, french, Display, out request ),
				_ => false
			} );
		}

		private void AwaitReply( object check, bool requested )
		{
			if ( !Current() || !ReferenceEquals( check, revision ) ) return;
			showStatus( requested ? (french ? "En attente de la réponse privée." : "Awaiting private reply.")
				: (french ? "Demande indisponible." : "Request unavailable.") );
		}

		public void Dispose()
		{
			disposed = true;
			Retire();
		}
	}

	/// <summary>Call beside AddButtons for a read-only command reference. No roll is requested.</summary>
	public static void ShowDieOptions( Action<string> addLine )
	{
		addLine( "Supported dice — the server operator chooses which are enabled." );
		foreach ( var sides in CivilianDice.GetAll() )
		{
			if ( CivilianDice.TryGetCommand( sides, out var command ) )
				addLine( $"d{sides} — rp {command}" );
		}
	}

	/// <summary>Localize the phrase key with its English fallback. Bind the action to a player click.</summary>
	public static void AddButtons( Action<string, string, Action> addButton )
	{
		foreach ( var id in CivilianGestures.GetAll() )
		{
			addButton( CivilianGestures.GetPhraseKey( id ), CivilianGestures.GetFallback( id ),
				() => SocialActions.TryRequestGesture( id ) );
		}

		// Only the host chooses the face. Keep this separate from the gesture IDs.
		addButton( "drn.cityguide.gestures.roll", "Roll die", SocialActions.RequestDieRoll );
	}
}
#endif
