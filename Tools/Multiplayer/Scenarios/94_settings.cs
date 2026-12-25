// Client: change three settings through the Settings page's own draft and Apply. Used by 94-returning.
var draft = DarkRPNext.Client.DrnPlayerSettings.Begin( () => true );
if ( draft is null ) return "no draft";
var scale = draft.Set( "appearance.scale", "130" );
var compact = draft.Set( "appearance.compact", "on" );
var key = DarkRPNext.Client.DrnChord.TryParse( "K", out var chord )
	&& draft.SetChord( DarkRPNext.Client.DrnControl.Inventory, chord );
return $"{DarkRPNext.Client.DrnPlayerSettings.Apply( draft )} scale={scale} compact={compact} key={key}";
