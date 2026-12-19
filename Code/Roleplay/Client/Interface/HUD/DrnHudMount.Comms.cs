#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Communication's party, business and job lines (DrnComms.LineArrived, 53e50a7) as a short toast in the HUD notice
// stack: "[Party] Sam: on my way". Muted senders never raise the event; the local player's own lines are skipped.
// The full history is in Messages › Channels.
internal sealed partial class DrnHudMount
{
    private static bool channelLinesHeard;
    internal const int ChannelToastChars = 90;

    internal static string ChannelToast( DrnChannelLine line )
    {
        if ( line is null || string.IsNullOrWhiteSpace( line.Text ) ) return null;
        var from = string.IsNullOrWhiteSpace( line.FromName ) ? "Someone" : line.FromName.Trim();
        var text = line.Text.Trim().ReplaceLineEndings( " " );
        if ( text.Length > ChannelToastChars ) text = text[..(ChannelToastChars - 1)].TrimEnd() + "…";
        return $"[{DrnCommsText.ChannelName( line.Channel )}] {from}: {text}";
    }

    private static void ShowChannelLine( DrnChannelLine line )
    {
        if ( line is null || line.From != 0 && line.From == (Connection.Local?.SteamId.Value ?? 0) ) return;
        if ( ChannelToast( line ) is not { } text ) return;
        var accent = Color.TryParse( DrnTheme.Current?.Accent, out var c ) ? c : Color.White;
        Notices.AddNotice( "forum", accent, text, 5 );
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
