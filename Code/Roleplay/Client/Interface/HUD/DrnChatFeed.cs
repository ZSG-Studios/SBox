#if !SERVER
using Sandbox;
using Sandbox.Platform;

namespace DarkRPNext.Client;

/// <summary>Takes every chat message this client receives into the chat box. It never suppresses or changes one.</summary>
internal sealed class DrnChatFeed : GameObjectSystem<DrnChatFeed>, IChatEvent
{
    public DrnChatFeed( Scene scene ) : base( scene ) { }

    void IChatEvent.OnChatMessage( ChatMessageEvent message )
    {
        if ( message.Suppress || Scene != Game.ActiveScene || Application.IsDedicatedServer ) return;
        // A listen host sees each message before its recipient filter: show only what is addressed to it.
        if ( message.RecipientFilter != null && Connection.Local is { } local && !message.RecipientFilter( local ) ) return;
        if ( message.Sender is { } sender ) DrnChat.Said( sender.DisplayName, message.Message, RealTime.NowDouble );
        else DrnChat.Add( "", "", message.Message, true, RealTime.NowDouble );
    }
}
#endif
