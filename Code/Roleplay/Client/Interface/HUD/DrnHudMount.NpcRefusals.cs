#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// When the host refuses Use on a city NPC (GameManager.NpcPostRefused, Places & NPCs 8c8b806), the player sees a short
// English reason in the HUD's notice stack, the same place and look as building refusals.
internal sealed partial class DrnHudMount
{
    private static bool npcRefusalsHeard;

    internal static string NpcRefusalText( DrnNpcPostRefusal refusal ) => refusal switch
    {
        DrnNpcPostRefusal.TooFar => "Move closer to them.",
        DrnNpcPostRefusal.NotAlive => "You can't do that right now.",
        DrnNpcPostRefusal.Gone => "They've left their post.",
        _ => null
    };

    private static void ShowNpcRefusal( DrnNpcPostRefusal refusal )
    {
        if ( NpcRefusalText( refusal ) is not { } text ) return;
        var danger = Color.TryParse( DrnTheme.Current?.Danger, out var c ) ? c : Color.Red;
        Notices.AddNotice( "block", danger, text, 4 );
    }

    // Once per load; removing first keeps a hotload from adding the handler twice.
    private static void HearNpcRefusals()
    {
        if ( npcRefusalsHeard ) return;
        npcRefusalsHeard = true;
        GameManager.NpcPostRefused -= ShowNpcRefusal;
        GameManager.NpcPostRefused += ShowNpcRefusal;
    }
}
#endif
