#if !SERVER
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

public partial class DrnVoiceCard
{
	// Editor dev session only: rp_dev_hud_voice on shows you talking and two sample speakers, for the screen check
	// (real voice needs a microphone and a second player). DrnDevSession.Active is false on servers and outside the editor.
	private static bool devSample;

	[ConCmd( "rp_dev_hud_voice", Help = "Editor dev session: on shows the HUD talking card with you and two sample speakers; off restores live voice." )]
	public static void DevVoice( string state )
	{
		if ( !DrnDevSession.Active ) return;
		devSample = state is "on" or "1";
		Log.Info( $"Dev HUD voice sample: {(devSample ? "on" : "off")}." );
	}

	partial void Read( ref bool self, List<string> others )
	{
		if ( devSample && DrnDevSession.Active )
		{
			self = true;
			others.Add( "Sam Carter" );
			others.Add( "Riley Moss" );
			return;
		}
		self = DrnCommsVoice.IsTalking( Connection.Local );
		foreach ( var c in DrnCommsVoice.TalkingNearby() ) others.Add( c?.DisplayName );
	}
}
#endif
