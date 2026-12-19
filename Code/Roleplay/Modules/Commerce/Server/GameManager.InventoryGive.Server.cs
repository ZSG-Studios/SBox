using DarkRPNext;

public sealed partial class GameManager
{
	private bool CurrentGiveParticipant( Connection peer ) =>
		peer is { IsActive: true } && ReferenceEquals( Connection.Find( peer.Id ), peer )
		&& Connection.All.Contains( peer ) && ProfileReady( peer );

	private bool LiveGiveActor( Connection peer, Player pawn ) =>
		pawn.IsValid() && pawn.Active && pawn.Health > 0 && pawn.Scene == Scene && !pawn.GameObject.IsDestroyed
		&& pawn.Controller.IsValid() && pawn.Controller.Active && pawn.Controller.GameObject == pawn.GameObject
		&& ReferenceEquals( pawn.Network.Owner, peer ) && IsCurrentPlayerData( pawn.PlayerData, peer );

	private void ShowInventoryGivePreview( Connection caller, string recipientAccount, string id, int quantity, bool french ) =>
		CheckInventoryGive( caller, recipientAccount, id, quantity, french, false );

	private void CheckInventoryGive( Connection caller, string recipientAccount, string id, int quantity, bool french, bool aimed )
	{
		const int range = 160;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !CurrentGiveParticipant( caller ) ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;

		var source = Accounts.Get( caller.Id );
		bool CurrentSender() => CurrentGiveParticipant( caller ) && sessions[caller.Id] == session
			&& ReferenceEquals( source, Accounts.Get( caller.Id ) );
		if ( !RpConfig.EnsureLoaded() || !CurrentSender() || !RpConfig.Current.Enabled( "Characters" ) ) return;
		if ( !RpConfig.Current.Enabled( "Inventory" ) )
		{
			Reply( caller, french ? "Inventaire désactivé." : "Inventory is disabled." );
			return;
		}

		var settings = RpConfig.Current;
		long account = 0;
		if ( quantity is < 1 or > 8 || !Purchase.ValidProduct( id )
			|| source.Inventory.GetValueOrDefault( id ) < quantity )
		{
			Reply( caller, french ? "Vérifiez l’objet et la quantité détenue (1 à 8)." : "Check the item ID and held quantity (1–8)." );
			return;
		}
		if ( !aimed && (recipientAccount is not { Length: >= 1 and <= 19 } || recipientAccount[0] == '0'
			|| !recipientAccount.All( c => c is >= '0' and <= '9' ) || !long.TryParse( recipientAccount, out account )
			|| account <= 0 || account == source.Account) )
		{
			Reply( caller, french ? "Vérifiez le compte du destinataire." : "Check the other account." );
			return;
		}

		// Pin the sender across the trace. NearbyPlayerTarget checks the exact hit
		// against FindLivePlayer before returning the connection.
		var from = FindLivePlayer( caller );
		var sourceController = from.IsValid() ? from.Controller : null;
		var hit = aimed && LiveGiveActor( caller, from ) ? NearbyPlayerTarget( caller, range ) : null;
		if ( !CurrentSender() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		if ( hit is not null ) account = hit.SteamId.Value;

		var recipient = hit;
		if ( !aimed )
			recipient = Connection.All.FirstOrDefault( peer => peer.SteamId.Value == account );

		var eligible = false;
		if ( account > 0 && account != source.Account && CurrentGiveParticipant( recipient ) && recipient.Id != caller.Id )
		{
			var other = sessions[recipient.Id];
			var target = Accounts.Get( recipient.Id );
			var to = FindLivePlayer( recipient );
			var targetController = to.IsValid() ? to.Controller : null;
			eligible = target.Account == account && target.Inventory.GetValueOrDefault( id ) <= int.MaxValue - quantity
				&& Connection.All.Count( peer => peer.SteamId.Value == account ) == 1
				&& CurrentGiveParticipant( recipient ) && sessions[recipient.Id] == other
				&& ReferenceEquals( target, Accounts.Get( recipient.Id ) )
				&& ReferenceEquals( FindLivePlayer( caller ), from ) && ReferenceEquals( FindLivePlayer( recipient ), to )
				&& LiveGiveActor( caller, from ) && LiveGiveActor( recipient, to ) && from != to
				&& ReferenceEquals( from.Controller, sourceController ) && ReferenceEquals( to.Controller, targetController )
				&& from.WorldPosition.Distance( to.WorldPosition ) <= range;
		}

		if ( !CurrentSender() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		if ( !eligible )
		{
			Reply( caller, french ? $"Aperçu indisponible. Les deux joueurs doivent être actifs à {range} unités maximum."
				: $"Preview unavailable. Both players must be active within {range} units." );
			return;
		}

		if ( aimed )
		{
			Reply( caller, french
				? $"Aperçu uniquement — {id} × {quantity} vers le joueur visé. Transfert indisponible. Aucun objet déplacé."
				: $"Preview only — {id} × {quantity} to the targeted player. Transfers unavailable. No items moved." );
			return;
		}

		Reply( caller, french
			? $"Aperçu uniquement — {id} × {quantity} vers {account}. Transfert indisponible. Aucun objet déplacé."
			: $"Preview only — {id} × {quantity} to {account}. Transfers unavailable. No items moved." );
	}
}
