#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Communication's party, business and job lines (DrnComms.LineArrived) go into the chat box with the rest of the talk.
// The full history is in Messages › Channels.
internal sealed partial class DrnHudMount
{
    private static bool channelLinesHeard;
    // The chat box shows these lines, the player's own included; muted senders never raise the event.
    private static void ShowChannelLine( DrnChannelLine line )
    {
        if ( line is null ) return;
        var from = string.IsNullOrWhiteSpace( line.FromName ) ? "Someone" : line.FromName.Trim();
        DrnChat.Add( DrnCommsText.ChannelName( line.Channel ), from, line.Text, false, RealTime.NowDouble );
    }

    // Once per load; removing first keeps a hotload from adding the handler twice.
    private static void HearChannelLines()
    {
        if ( channelLinesHeard ) return;
        channelLinesHeard = true;
        DrnComms.LineArrived -= ShowChannelLine;
        DrnComms.LineArrived += ShowChannelLine;
    }
}
#endif
