using System;
using System.Linq;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>One Discord channel the owner wants entries posted to. The address is a secret: it stays on the server.</summary>
internal sealed record DrnLogWebhook
{
	public string Url { get; init; } = "";
	/// <summary>Category names as in <see cref="DrnLogCategory"/>. None listed: every category that may be forwarded.</summary>
	public string[] Categories { get; init; } = [];
}

/// <summary>
/// The server owner's log settings, <c>darkrp/logging.json</c> in the server's data folder
/// (Docs/Logging.md). Absent file or field: the default. A file that can't be read keeps the defaults.
/// </summary>
internal sealed record DrnLogPolicy
{
	public int RetentionDays { get; init; } = 30;
	public int MaxMegabytes { get; init; } = 500;
	public bool JoinNotice { get; init; } = true;
	public string JoinNoticeText { get; init; } = "Chat and activity on this server are logged for staff.";
	public bool LogDamage { get; init; } = true;
	/// <summary>Category names only readers with <c>drn.audit.read</c> may search.</summary>
	public string[] StaffOnlyCategories { get; init; } = [];
	/// <summary>Discord channels that get new entries; none by default.</summary>
	public DrnLogWebhook[] Webhooks { get; init; } = [];

	internal bool StaffOnly( DrnLogCategory category ) => Unclear || StaffOnlyCategories?.Any( c =>
		string.Equals( c, category.ToString(), StringComparison.OrdinalIgnoreCase ) ) == true;

	/// <summary>A restriction was asked for that can't be followed, so everything is restricted until it is put right.</summary>
	internal bool Unclear => Broken || StaffOnlyCategories?.Any( c => !Enum.GetNames<DrnLogCategory>().Contains( c, StringComparer.OrdinalIgnoreCase ) ) == true;

	/// <summary>The settings file is there but could not be read.</summary>
	internal bool Broken { get; init; }

	/// <summary>The category bits a reader without the audit permission may ask for.</summary>
	internal int OpenCategories => Enum.GetValues<DrnLogCategory>().Where( c => !StaffOnly( c ) ).Sum( c => 1 << (int)c );

	internal const string Path = "darkrp/logging.json";

	internal static DrnLogPolicy Load()
	{
		try
		{
			if ( !FileSystem.Data.FileExists( Path ) ) return new();
			var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
			var read = (JsonSerializer.Deserialize<DrnLogPolicy>( FileSystem.Data.ReadAllText( Path ), options ) ?? new()).Bounded();
			if ( read.Unclear ) Log.Warning( $"[drn.logs] {Path}: StaffOnlyCategories has a name that is not a category ({string.Join( ", ", Enum.GetNames<DrnLogCategory>() )}). Every category is staff-only until it is fixed." );
			return read;
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.logs] {Path} could not be read; using the defaults. {e.Message}" );
			// It may have held restrictions, so keep every category to staff until it reads again.
			return new() { Broken = true };
		}
	}

	internal DrnLogPolicy Bounded() => this with
	{
		RetentionDays = Math.Clamp( RetentionDays, 1, 3650 ),
		MaxMegabytes = Math.Clamp( MaxMegabytes, 10, 100_000 ),
		JoinNoticeText = DrnLogQueue.Clip( JoinNoticeText, 200 )
	};
}
