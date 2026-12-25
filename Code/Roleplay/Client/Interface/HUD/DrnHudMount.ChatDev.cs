#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

// Editor dev session only: rp_dev_chat lines | open | close. Sample lines for screenshots; DrnDevSession.Active is false on
// servers and outside the editor.
internal sealed partial class DrnHudMount
{
    [ConCmd( "rp_dev_chat", Help = "Editor dev session: rp_dev_chat lines | open | close." )]
    public static void DevChat( string what )
    {
        if ( !DrnDevSession.Active ) return;
        var mount = Game.ActiveScene?.GetSystem<DrnHudMount>();
        var now = RealTime.NowDouble;
        switch ( (what ?? "").Trim().ToLowerInvariant() )
        {
            case "lines":
                DrnChat.Said( "Sam Ortega", "Anyone selling a car near the bank?", now );
                DrnChat.Said( "Riley", "/yell Police! Stay where you are!", now );
                DrnChat.Said( "Morgan", "/whisper meet me behind the store in five minutes, bring the parts and do not tell anyone about it", now );
                DrnChat.Said( "Alex", "/team heading to the vault", now );
                DrnChat.Add( "Party", "Jo", "on my way", false, now );
                DrnChat.Said( "Casey", "* shrugs *", now );
                DrnChat.Add( "", "", "Jamie has joined the game", true, now );
                break;
            case "open": mount?.chat?.DevShow( true ); break;
            case "close": mount?.chat?.DevShow( false ); break;
        }
    }
}
#endif
