using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Centres an icon by the shape it draws, not by its label's box, and gives icons one visual size. The numbers are read
/// from the engine's Material Symbols Outlined font: measure
/// when an icon is added. A name not listed here is taken as centred, with the font's usual size.
/// </summary>
internal static class DrnIconCentre
{
	/// <summary>The drawn shape, in parts of the font size: how far its middle lies from the label box's middle, and
	/// its width and height.</summary>
	internal readonly record struct Shape( float X, float Y, float Width, float Height );

	// The font's line is 1.2 times its size. The engine takes a line height as a multiple of that line, not of the font
	// size, so the label asks for 100%: a px height of 1.2 times the font drew every icon 0.12 of the font size low.
	private const float Line = 1.2f;

	private static readonly Shape Usual = new( 0f, 0f, 0.75f, 0.75f );

	private static readonly Dictionary<string, Shape> shapes = new()
	{
		{ "person", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "local_shipping", new( 0f, 0f, 0.9167f, 0.6667f ) },
		{ "local_police", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "build", new( 0f, 0f, 0.75f, 0.75f ) },
		{ "local_taxi", new( 0f, 0f, 0.75f, 0.75f ) },
		{ "account_balance", new( 0f, -0.0417f, 0.8333f, 0.8333f ) },
		{ "medical_services", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "emergency", new( 0f, 0f, 0.7208f, 0.75f ) },
		{ "restaurant", new( -0.0208f, 0f, 0.625f, 0.8333f ) },
		{ "security", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "badge", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "work", new( 0f, -0.0208f, 0.8333f, 0.7917f ) },
		{ "attach_money", new( 0f, 0f, 0.3896f, 0.75f ) },
		{ "groups", new( 0f, 0f, 1f, 0.5f ) },
		{ "drafts", new( 0f, -0.0417f, 0.8333f, 0.8333f ) },
		{ "outgoing_mail", new( 0f, -0.0208f, 0.8333f, 0.7083f ) },
		{ "account_balance_wallet", new( 0.0208f, 0f, 0.7917f, 0.75f ) },
		{ "account_tree", new( 0f, 0f, 0.8333f, 0.75f ) },
		{ "add", new( 0f, 0f, 0.5833f, 0.5833f ) },
		{ "add_business", new( 0f, 0.0625f, 0.9167f, 0.7917f ) },
		{ "add_moderator", new( 0.0417f, 0f, 0.75f, 0.8333f ) },
		{ "admin_panel_settings", new( 0.0417f, 0f, 0.75f, 0.8333f ) },
		{ "airline_seat_recline_normal", new( 0f, 0f, 0.5f, 0.8333f ) },
		{ "airport_shuttle", new( 0f, 0f, 0.9167f, 0.5833f ) },
		{ "ambulance", new( 0.0417f, -0.0208f, 0.8333f, 0.9583f ) },
		{ "apparel", new( 0f, 0f, 0.8736f, 0.75f ) },
		{ "apps", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "arrow_back", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "assignment", new( 0f, -0.0417f, 0.75f, 0.8333f ) },
		{ "assignment_ind", new( 0f, -0.0417f, 0.75f, 0.8333f ) },
		{ "back_hand", new( -0.0375f, 0f, 0.825f, 0.9167f ) },
		{ "backpack", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "backspace", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "bakery_dining", new( 0f, 0f, 0.9167f, 0.5833f ) },
		{ "bar_chart", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "blender", new( -0.0625f, 0f, 0.625f, 0.8333f ) },
		{ "block", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "bolt", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "bookmark", new( 0f, 0f, 0.5833f, 0.75f ) },
		{ "bookmark_add", new( 0.0417f, 0f, 0.6667f, 0.75f ) },
		{ "business", new( 0f, 0f, 0.8333f, 0.75f ) },
		{ "business_center", new( 0f, -0.0208f, 0.8333f, 0.7917f ) },
		{ "campaign", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "car_crash", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "carpenter", new( -0.0125f, -0.013f, 0.7167f, 0.849f ) },
		{ "category", new( 0.0208f, 0f, 0.7917f, 0.8333f ) },
		{ "celebration", new( 0.0323f, -0.0104f, 0.8979f, 0.8542f ) },
		{ "chair", new( 0f, 0f, 0.9167f, 0.75f ) },
		{ "check", new( 0f, -0.0005f, 0.6792f, 0.501f ) },
		{ "check_circle", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "checkroom", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "chevron_left", new( -0.0125f, 0f, 0.3083f, 0.5f ) },
		{ "chevron_right", new( -0.0125f, 0f, 0.3083f, 0.5f ) },
		{ "cleaning_services", new( 0f, 0f, 0.75f, 0.9167f ) },
		{ "close", new( 0f, 0f, 0.5833f, 0.5833f ) },
		{ "cloud_off", new( 0f, 0.0292f, 0.9167f, 0.825f ) },
		{ "comments_disabled", new( -0.0276f, 0.0271f, 0.8885f, 0.8875f ) },
		{ "confirmation_number", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "construction", new( -0.0099f, -0.0005f, 0.7719f, 0.751f ) },
		{ "content_copy", new( -0.0208f, 0f, 0.7083f, 0.8333f ) },
		{ "cookie", new( 0f, -0.0005f, 0.8333f, 0.8344f ) },
		{ "delete", new( 0f, 0f, 0.6667f, 0.75f ) },
		{ "delete_sweep", new( 0f, -0.0104f, 0.8333f, 0.6042f ) },
		{ "deployed_code", new( 0f, 0f, 0.75f, 0.8333f ) },
		{ "description", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "directions_car", new( 0f, 0.0417f, 0.75f, 0.6667f ) },
		{ "directions_run", new( -0.0417f, 0.0104f, 0.6667f, 0.8958f ) },
		{ "diversity_3", new( 0f, 0f, 0.9167f, 0.6667f ) },
		{ "download", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "egg", new( 0f, 0f, 0.5833f, 0.75f ) },
		{ "engineering", new( 0f, 0f, 0.9125f, 0.75f ) },
		{ "event", new( 0f, 0f, 0.75f, 0.8333f ) },
		{ "explore", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "extension", new( 0.0208f, -0.0417f, 0.7917f, 0.8333f ) },
		{ "fact_check", new( 0f, 0f, 0.8333f, 0.75f ) },
		{ "file_download", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "filter_alt_off", new( -0.0292f, 0.0292f, 0.825f, 0.825f ) },
		{ "flag", new( 0.0208f, 0.0208f, 0.625f, 0.7083f ) },
		{ "flashlight_on", new( 0f, 0f, 0.5f, 0.8333f ) },
		{ "flight", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "format_color_reset", new( -0.0292f, 0.0125f, 0.825f, 0.8583f ) },
		{ "format_quote", new( 0.0208f, 0f, 0.7083f, 0.5f ) },
		{ "forum", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "front_hand", new( 0.0208f, 0f, 0.7083f, 0.9167f ) },
		{ "functions", new( 0f, 0f, 0.5f, 0.6667f ) },
		{ "garage", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "gavel", new( 0.0417f, -0.0208f, 0.75f, 0.7917f ) },
		{ "gpp_bad", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "group", new( 0f, 0f, 0.9167f, 0.6667f ) },
		{ "group_add", new( 0f, 0f, 1f, 0.6667f ) },
		{ "group_off", new( -0.0068f, 0.0286f, 0.9302f, 0.8844f ) },
		{ "hail", new( -0.0208f, 0f, 0.625f, 0.8333f ) },
		{ "handshake", new( -0.0002f, 0f, 0.9171f, 0.8333f ) },
		{ "handyman", new( -0.001f, -0.0208f, 0.8312f, 0.875f ) },
		{ "hardware", new( 0f, 0f, 0.6667f, 0.75f ) },
		{ "healing", new( 0f, 0f, 0.8312f, 0.8312f ) },
		{ "health_and_safety", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "heart_broken", new( 0f, 0.0193f, 0.8333f, 0.7885f ) },
		{ "help", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "help_outline", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "highlight", new( 0f, 0f, 0.7083f, 0.8333f ) },
		{ "home", new( 0f, 0f, 0.6667f, 0.75f ) },
		{ "hourglass_empty", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "house", new( 0f, -0.0208f, 0.9167f, 0.7083f ) },
		{ "how_to_reg", new( 0f, 0.0083f, 0.8333f, 0.6833f ) },
		{ "how_to_vote", new( 0f, 0.0109f, 0.75f, 0.8115f ) },
		{ "icecream", new( 0f, 0f, 0.75f, 0.9167f ) },
		{ "info", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "input", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "inventory", new( 0.0323f, -0.0417f, 0.8146f, 0.8333f ) },
		{ "inventory_2", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "key", new( 0.0208f, 0f, 0.9583f, 0.5f ) },
		{ "key_off", new( 0.0208f, 0.0297f, 0.9583f, 0.8219f ) },
		{ "keyboard", new( 0f, 0f, 0.8333f, 0.5833f ) },
		{ "link_off", new( -0.0125f, 0.0292f, 0.8583f, 0.825f ) },
		{ "liquor", new( 0.0208f, 0f, 0.7917f, 0.8333f ) },
		{ "local_atm", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "local_cafe", new( 0.0417f, 0f, 0.75f, 0.75f ) },
		{ "local_drink", new( 0f, 0f, 0.75f, 0.8333f ) },
		{ "local_gas_station", new( 0.0104f, 0f, 0.6875f, 0.75f ) },
		{ "local_parking", new( 0.0208f, 0f, 0.5417f, 0.75f ) },
		{ "local_pizza", new( 0f, 0.0208f, 0.8333f, 0.7917f ) },
		{ "local_post_office", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "location_city", new( 0f, -0.0208f, 0.75f, 0.7917f ) },
		{ "location_on", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "lock", new( 0f, -0.0208f, 0.6667f, 0.875f ) },
		{ "lock_open", new( 0f, -0.0208f, 0.6667f, 0.875f ) },
		{ "lock_person", new( 0.0625f, 0f, 0.7917f, 0.9167f ) },
		{ "lunch_dining", new( 0f, 0f, 0.8333f, 0.75f ) },
		{ "mail", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "mark_email_read", new( 0.0208f, 0.0417f, 0.875f, 0.75f ) },
		{ "markunread_mailbox", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "masks", new( 0f, 0f, 0.8333f, 0.5f ) },
		{ "medication", new( 0f, 0f, 0.5833f, 0.75f ) },
		{ "menu", new( 0f, 0f, 0.75f, 0.5f ) },
		{ "menu_book", new( 0f, 0f, 0.9167f, 0.6667f ) },
		{ "money", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "monitor_heart", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "more_time", new( 0.0208f, -0.0417f, 0.875f, 0.8333f ) },
		{ "north", new( 0f, 0f, 0.5833f, 0.8333f ) },
		{ "north_east", new( -0.0208f, 0.0208f, 0.625f, 0.625f ) },
		{ "notifications", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "notifications_off", new( -0.0292f, 0.0125f, 0.825f, 0.8583f ) },
		{ "nutrition", new( 0f, -0.0212f, 0.5833f, 0.7924f ) },
		{ "output", new( 0.0208f, 0f, 0.7917f, 0.75f ) },
		{ "package_2", new( 0f, 0f, 0.75f, 0.8333f ) },
		{ "paid", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "pan_tool", new( -0.0375f, 0f, 0.825f, 0.9167f ) },
		{ "payments", new( 0f, 0f, 0.9167f, 0.6667f ) },
		{ "percent", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "person_add", new( 0f, 0f, 0.9167f, 0.6667f ) },
		{ "person_off", new( -0.0297f, 0.0297f, 0.826f, 0.826f ) },
		{ "person_pin", new( 0f, 0.0208f, 0.75f, 0.875f ) },
		{ "person_pin_circle", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "person_remove", new( -0.0208f, 0f, 0.875f, 0.6667f ) },
		{ "person_search", new( 0.0521f, 0.0729f, 0.8542f, 0.8125f ) },
		{ "place", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "play_arrow", new( 0.0625f, 0f, 0.4583f, 0.5833f ) },
		{ "playlist_add", new( 0.0208f, 0.0417f, 0.7917f, 0.5833f ) },
		{ "power_settings_new", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "push_pin", new( 0f, 0.0417f, 0.5f, 0.8333f ) },
		{ "radio", new( 0f, -0.0208f, 0.8333f, 0.875f ) },
		{ "receipt", new( 0f, 0f, 0.75f, 0.8333f ) },
		{ "receipt_long", new( 0f, 0f, 0.75f, 0.8333f ) },
		{ "record_voice_over", new( 0f, -0.0198f, 0.9167f, 0.7896f ) },
		{ "refresh", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "remove", new( 0f, 0f, 0.5833f, 0.0833f ) },
		{ "remove_moderator", new( -0.0292f, 0.0125f, 0.825f, 0.8583f ) },
		{ "replay", new( 0f, -0.0208f, 0.75f, 0.875f ) },
		{ "restart_alt", new( 0f, -0.0115f, 0.6667f, 0.7687f ) },
		{ "restaurant_menu", new( -0.001f, 0f, 0.75f, 0.75f ) },
		{ "savings", new( 0f, -0.0208f, 0.8333f, 0.7917f ) },
		{ "schedule", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "schedule_send", new( 0.0208f, 0.0417f, 0.7917f, 0.75f ) },
		{ "search_off", new( 0f, 0.0208f, 0.8333f, 0.7917f ) },
		{ "sell", new( -0.0005f, 0f, 0.8323f, 0.8333f ) },
		{ "send", new( 0.0208f, 0f, 0.7917f, 0.6667f ) },
		{ "send_money", new( 0f, 0f, 1f, 0.6667f ) },
		{ "sensors", new( 0f, 0f, 0.8333f, 0.5896f ) },
		{ "sentiment_satisfied", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "set_meal", new( 0f, -0.0214f, 0.9167f, 0.7906f ) },
		{ "settings", new( 0f, 0f, 0.8375f, 0.8333f ) },
		{ "shield", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "shield_person", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "shopping_bag", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "shopping_cart", new( -0.0421f, 0f, 0.8326f, 0.8333f ) },
		{ "shopping_cart_checkout", new( -0.0271f, 0f, 0.8625f, 0.8333f ) },
		{ "sort", new( 0f, 0f, 0.75f, 0.5f ) },
		{ "south", new( 0f, 0f, 0.5833f, 0.8333f ) },
		{ "speed", new( 0f, 0f, 0.8334f, 0.6667f ) },
		{ "sports_bar", new( 0f, -0.0203f, 0.75f, 0.7906f ) },
		{ "star", new( 0f, -0.0208f, 0.8333f, 0.7917f ) },
		{ "storefront", new( 0.001f, 0f, 0.8372f, 0.75f ) },
		{ "straighten", new( 0f, 0f, 0.8333f, 0.5f ) },
		{ "support", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "support_agent", new( 0f, 0f, 0.8333f, 0.75f ) },
		{ "swap_horiz", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "swords", new( 0f, -0.0042f, 0.8333f, 0.8333f ) },
		{ "target", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "texture", new( 0.0005f, 0f, 0.751f, 0.75f ) },
		{ "thumb_down", new( -0.0208f, 0.0417f, 0.875f, 0.8333f ) },
		{ "timer", new( 0f, -0.0208f, 0.75f, 0.875f ) },
		{ "touch_app", new( -0.0276f, -0.0208f, 0.7219f, 0.875f ) },
		{ "toys_and_games", new( 0f, 0f, 0.75f, 0.8333f ) },
		{ "trending_up", new( 0f, 0f, 0.8333f, 0.5f ) },
		{ "trip_origin", new( 0f, 0f, 0.8333f, 0.8333f ) },
		{ "undo", new( 0f, -0.0208f, 0.6667f, 0.625f ) },
		{ "upload", new( 0f, 0f, 0.6667f, 0.6667f ) },
		{ "vaccines", new( -0.0208f, 0.0104f, 0.7917f, 0.8542f ) },
		{ "verified", new( 0f, 0f, 0.9167f, 0.875f ) },
		{ "verified_user", new( 0f, 0f, 0.6667f, 0.8333f ) },
		{ "videocam_off", new( -0.0281f, 0.0292f, 0.8896f, 0.8875f ) },
		{ "view_week", new( 0f, 0f, 0.8333f, 0.6667f ) },
		{ "visibility", new( 0f, -0.0208f, 0.9167f, 0.625f ) },
		{ "visibility_off", new( 0f, 0.0292f, 0.9167f, 0.825f ) },
		{ "volunteer_activism", new( -0.0208f, 0.0104f, 0.875f, 0.8542f ) },
		{ "warning", new( 0f, -0.0208f, 0.9167f, 0.7917f ) },
		{ "water_full", new( 0f, 0f, 0.75f, 0.8333f ) },
	};

	internal static Shape Of( string icon ) => icon is not null && shapes.TryGetValue( icon, out var shape ) ? shape : Usual;

	/// <summary>
	/// Inline style for an icon that stays in its parent's flex layout (the parent centres its label box): moves the
	/// drawn shape to that box's middle and scales it to the usual size, so icons of different shapes look one size.
	/// Parts of the box only, so any font size works; layout does not change. Needs a label box one font size wide.
	/// </summary>
	internal static string Balance( string icon, Vector2 nudge = default )
	{
		var shape = Of( icon );
		var scale = Usual.Width / MathF.Max( shape.Width, shape.Height );
		return FormattableString.Invariant(
			$"transform: translateX( {(nudge.x - shape.X * scale) * 100:0.###}% ) translateY( {(nudge.y - shape.Y / Line * scale) * 100:0.###}% ) scale( {scale:0.###} );" );
	}

	/// <summary>
	/// The half pixel the engine drops when it centres an odd label in an even box (it floors every position), in parts of
	/// the label's size: pass it to <see cref="Balance"/>. Read it in Tick; a transform does not change the boxes it uses.
	/// </summary>
	internal static Vector2 Dropped( Panel glyph )
	{
		if ( !glyph.IsValid() || glyph.Parent is not { } plate ) return default;
		var own = glyph.Box.Rect;
		if ( own.Width < 1 || own.Height < 1 ) return default;
		var off = plate.Box.Rect.Center - own.Center;
		// More than a pixel is not rounding: the box is still being laid out, or its parent places it elsewhere on purpose.
		if ( MathF.Abs( off.x ) > 1 || MathF.Abs( off.y ) > 1 ) return default;
		return new Vector2( off.x / own.Width, off.y / own.Height );
	}

	/// <summary>
	/// Inline style for an icon beside text in a button, tab or rail row. Those rows round up to the nearest pixel; a shape
	/// that already sits low in its label (a car) would end a pixel low, so it keeps the engine's rounding down.
	/// </summary>
	internal static string Row( string icon ) => Of( icon ).Y > 0.015f ? "margin-top: 0px;" : "";

	/// <summary>
	/// Inline style for an IconPanel that is a direct child of a positioned box <paramref name="width"/> by
	/// <paramref name="height"/> units: its drawn shape sits in the box's middle and its longer side is
	/// <paramref name="side"/> units. The label covers the box and centres its own text; only the shape's own offset is
	/// moved, in percent. No px transform: the engine rounds each one up to a whole screen pixel, right and down.
	/// </summary>
	internal static string Style( string icon, float width, float height, float side )
	{
		var shape = Of( icon );
		var font = side / MathF.Max( shape.Width, shape.Height );
		return FormattableString.Invariant(
			$"position: absolute; left: 0px; top: 0px; width: 100%; height: 100%; justify-content: center; align-items: center; text-align: center; font-size: {font:0.###}px; line-height: 100%; transform: translateX( {-shape.X * font / width * 100:0.###}% ) translateY( {-shape.Y * font / height * 100:0.###}% );" );
	}
}
