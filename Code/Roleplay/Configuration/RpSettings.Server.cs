using System;
using System.Collections.Generic;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>Immutable server rules for one successful load.</summary>
public sealed partial class RpSettings
{
	internal record Rule( int Default, int Min, int Max );
	internal static readonly Dictionary<string, Rule> Rules = new()
	{
		[nameof( StartingBalance )] = new( 500, 0, 1_000_000_000 ),
		[nameof( DeliveryPay )] = new( 75, 1, 1_000_000 ),
		[nameof( MaxProps )] = new( 50, 0, 1_000 ),
		[nameof( MaxPropSize )] = new( 0, 0, 200 ),
		[nameof( PropSpawnCost )] = new( 0, 0, 100_000 ),
		[nameof( MaxWireLinks )] = new( 30, 0, 500 ),
		[nameof( DisconnectGraceSeconds )] = new( 180, 0, 86_400 ),
		[nameof( PropShareSeconds )] = new( 600, 1, 86_400 ),
		[nameof( MaxPropRecipients )] = new( 8, 0, 64 ),
		[nameof( MaxProperties )] = new( 3, 0, 100 ),
		[nameof( VoteDurationSeconds )] = new( 60, 10, 600 ),
		[nameof( VoteQuorumPercent )] = new( 50, 1, 100 ),
		[nameof( VoteResultSeconds )] = new( 300, 0, 3_600 ),
		[nameof( ProposalSupportTarget )] = new( 0, 0, 64 ),
		[nameof( MaxInventoryUnits )] = new( 0, 0, 1_000_000 ),
		[nameof( MaxInventoryStacks )] = new( 0, 0, 1_024 ),
		[nameof( MaxUnitsPerStack )] = new( 0, 0, 1_000_000 ),
		[nameof( MaxPersonalInventoryLocks )] = new( 64, 1, 64 ),
		[nameof( MaxDiscardUnitsPerAction )] = new( 8, 1, 8 ),
		[nameof( AppearanceCooldownMilliseconds )] = new( 500, 100, 10_000 ),
		[nameof( MaxGarageGrantsPerAdmission )] = new( 1_024, 1, 1_024 ),
		[nameof( MaxParkedVehicles )] = new( 32, 0, 32 ),
		[nameof( PropertyRefundPercent )] = new( 0, 0, 100 ),
		[nameof( StartingCash )] = new( 0, 0, 1_000_000_000 ),
		[nameof( BankDepositFeePercent )] = new( 0, 0, 50 ),
		[nameof( BankWithdrawFeePercent )] = new( 0, 0, 50 ),
		[nameof( BankTransferFeePercent )] = new( 0, 0, 50 ),
		[nameof( BankMaxPerTransaction )] = new( 0, 0, 1_000_000_000 ),
		[nameof( BankDailyLimit )] = new( 0, 0, 1_000_000_000 ),
		[nameof( CashDropOnDeathPercent )] = new( 100, 0, 100 ),
		[nameof( AtmUseDistance )] = new( 96, 48, 256 ),
		[nameof( GiveCashDistance )] = new( 128, 48, 512 )
	};

	private readonly Dictionary<string, bool> modules = new()
	{
		["Jobs"] = true,
		["Economy"] = true,
		["Characters"] = true,
		["PropProtection"] = true,
		["Building"] = true,
		["Commerce"] = true,
		["Inventory"] = true,
		["Property"] = true,
		["Voting"] = true,
		["Communication"] = true,
		["Law"] = true,
		["Moderation"] = true,
		["Vehicles"] = true,
		["JobSpawns"] = true,
		["Custody"] = true,
		["Appearance"] = true,
		["GarageSessionPasses"] = true,
		["GarageTenMinutePasses"] = true,
		["GarageIncomingOptIn"] = false,
		["FullStrengthTints"] = true,
		["ExtendedTints"] = true,
		["InventoryDiscard"] = true,
		["GarageGuestGrants"] = true,
		["Bank"] = true,
		// Players drop owned items and the weapon in their hands into the world (Server 98663d1). Off: drops are refused.
		["ItemDrops"] = true,
		// Processing stations turn inputs into products (Server P-11, darkrp/recipes.json). Off: no new processing starts.
		["Processing"] = true
	};

	private readonly Dictionary<string, int> values = new();
	private readonly HashSet<string> nonDiscardableProducts = new( StringComparer.Ordinal );
	// Match AppearancePresets without making the settings reader depend on the Characters module.
	private static readonly (string Key, int Full, int Light)[] clothingHues =
	{
		("sky_blue", 1, 5), ("sage", 2, 6), ("terracotta", 3, 7),
		("plum", 8, 12), ("amber", 9, 13), ("rose", 10, 14)
	};
	private readonly HashSet<string> disabledClothingHues = new( StringComparer.Ordinal );

	/// <summary>Hue policy only. Original always passes. Module and strength controls apply separately.</summary>
	public bool AllowsClothingHue( int preset )
	{
		if ( preset == 0 ) return true;
		foreach ( var hue in clothingHues )
			if ( preset == hue.Full || preset == hue.Light ) return !disabledClothingHues.Contains( hue.Key );
		return false;
	}

	private bool PaletteAllows( string key ) =>
		key is not ("plum" or "amber" or "rose") || Enabled( "ExtendedTints" );

	private bool PermitsTint( (string Key, int Full, int Light) hue, bool full ) =>
		modules["Characters"] && modules["Appearance"] && (!full || modules["FullStrengthTints"])
		&& PaletteAllows( hue.Key ) && AllowsClothingHue( full ? hue.Full : hue.Light );

	private bool LosesTint( RpSettings candidate, (string Key, int Full, int Light) hue, bool full ) =>
		PermitsTint( hue, full ) && !candidate.PermitsTint( hue, full );

	internal string TintRestrictionsTo( RpSettings candidate )
	{
		var light = new List<string>();
		var full = new List<string>();
		var blockedHues = new List<string>();
		var paletteRestricted = false;
		foreach ( var hue in clothingHues )
		{
			var lostLight = LosesTint( candidate, hue, false );
			var lostFull = LosesTint( candidate, hue, true );
			if ( !lostLight && !lostFull ) continue;
			if ( lostLight ) light.Add( hue.Key );
			if ( lostFull ) full.Add( hue.Key );
			if ( candidate.disabledClothingHues.Contains( hue.Key ) ) blockedHues.Add( hue.Key );
			if ( !candidate.PaletteAllows( hue.Key ) ) paletteRestricted = true;
		}
		if ( light.Count == 0 && full.Count == 0 ) return null;

		var reasons = new List<string>();
		if ( !candidate.modules["Characters"] ) reasons.Add( "Modules.Characters" );
		if ( !candidate.modules["Appearance"] ) reasons.Add( "Modules.Appearance" );
		if ( paletteRestricted ) reasons.Add( "Modules.ExtendedTints" );
		if ( full.Count > 0 && !candidate.modules["FullStrengthTints"] ) reasons.Add( "Modules.FullStrengthTints" );
		var message = "Newly blocked clothing tints";
		if ( light.Count > 0 ) message += $" · Light [{string.Join( ", ", light )}]";
		if ( full.Count > 0 ) message += $" · Full [{string.Join( ", ", full )}]";
		if ( reasons.Count > 0 ) message += $" · Disabled switches [{string.Join( ", ", reasons )}]";
		if ( blockedHues.Count > 0 ) message += $" · DisabledClothingHues [{string.Join( ", ", blockedHues )}]";
		return message + ". Original restore remains available.";
	}

	private string PermittedHues( bool full )
	{
		var keys = new List<string>();
		foreach ( var hue in clothingHues )
			if ( PermitsTint( hue, full ) ) keys.Add( hue.Key );
		return keys.Count == 0 ? "none" : string.Join( ", ", keys );
	}

	private string AppearancePreviewRow() =>
		$"Light [{PermittedHues( false )}] · Full [{PermittedHues( true )}] · AppearanceCooldownMilliseconds = {AppearanceCooldownMilliseconds} ms";

	internal string DescribeAppearancePreview( RpSettings active )
	{
		var baseline = active?.AppearancePreviewRow() ?? "No active snapshot to compare.";
		var result = $"Appearance policy dry run valid, not applied\nActive · {baseline}\nProposed · {AppearancePreviewRow()}";
		if ( active != null )
		{
			var lost = new List<int>();
			foreach ( var hue in clothingHues )
			{
				if ( active.LosesTint( this, hue, true ) ) lost.Add( hue.Full );
				if ( active.LosesTint( this, hue, false ) ) lost.Add( hue.Light );
			}
			if ( lost.Count > 0 )
			{
				lost.Sort();
				result += $"\nNewly unavailable preset IDs for saved looks = {string.Join( ", ", lost )}.";
			}
		}
		return result + "\nOriginal (0) remains available during cooldown and when customization is disabled.";
	}

	internal string DescribeAppearance()
	{
		var disabled = new List<string>();
		foreach ( var module in new[] { "Characters", "Appearance", "ExtendedTints", "FullStrengthTints" } )
			if ( !Enabled( module ) ) disabled.Add( "Modules." + module );

		var hues = PermittedHues( false );
		var full = PermittedHues( true );
		var switches = disabled.Count == 0 ? "none" : string.Join( ", ", disabled );
		return $"Active clothing policy · Original restore always allowed\nPermitted light hues = {hues}\nPermitted full hues = {full}"
			+ $"\nDisabled switches = {switches}\nDisabledClothingHues = {DescribeDisabledHues()}"
			+ $"\nAppearanceCooldownMilliseconds = {AppearanceCooldownMilliseconds} ms (configured interval for new changes)";
	}

	internal string DescribeUniformTint( int? suggestion ) =>
		suggestion is int preset ? DescribeTint( preset, uniform: true ) : "no suggestion";

	internal string DescribeAppearancePreset( int preset ) => preset == 0
		? "Personal preset 0 · Original restore always allowed, including during cooldown."
		: DescribeTint( preset, uniform: false );

	private string DescribeTint( int preset, bool uniform )
	{
		var blocked = new List<string>();
		if ( !Enabled( "Characters" ) ) blocked.Add( "Modules.Characters" );
		if ( uniform && !Enabled( "Jobs" ) ) blocked.Add( "Modules.Jobs" );
		if ( !Enabled( "Appearance" ) ) blocked.Add( "Modules.Appearance" );
		foreach ( var hue in clothingHues )
		{
			if ( preset != hue.Full && preset != hue.Light ) continue;
			if ( !AllowsClothingHue( preset ) ) blocked.Add( $"DisabledClothingHues ({hue.Key})" );
			if ( preset == hue.Full && !Enabled( "FullStrengthTints" ) ) blocked.Add( "Modules.FullStrengthTints" );
			if ( !PaletteAllows( hue.Key ) ) blocked.Add( "Modules.ExtendedTints" );
			if ( !uniform )
			{
				var full = preset == hue.Full;
				var label = $"Personal preset {preset} · {hue.Key} · {(full ? "full" : "light")}";
				return PermitsTint( hue, full ) ? $"{label} · Approved by active settings."
					: $"{label} · Restricted by {string.Join( ", ", blocked )}.";
			}
			return blocked.Count == 0 ? $"{preset} passes tint checks"
				: $"warning, {preset} blocked by {string.Join( ", ", blocked )}";
		}
		return uniform ? "warning, unsupported suggestion" : $"Unsupported clothing preset {preset}.";
	}

	private string DescribeDisabledHues()
	{
		var names = new List<string>( disabledClothingHues );
		names.Sort( StringComparer.Ordinal );
		return "[" + string.Join( ", ", names ) + "]";
	}

	/// <summary>Product policy only. Module gates and personal locks still apply separately.</summary>
	internal bool CanDiscardProduct( string id ) =>
		AddonMetadata.ValidId( id ) && !nonDiscardableProducts.Contains( id );

	private RpSettings()
	{
		foreach ( var rule in Rules ) values.Add( rule.Key, rule.Value.Default );
	}

	/// <summary>Case-insensitive lookup. Unknown modules are disabled.</summary>
	public bool Enabled( string module ) => TryGetModule( module, out var enabled ) && enabled;

	/// <summary>Return true for a known module even when its switch is off.</summary>
	public bool TryGetModule( string module, out bool enabled )
	{
		foreach ( var entry in modules )
		{
			if ( !string.Equals( module, entry.Key, StringComparison.OrdinalIgnoreCase ) ) continue;
			enabled = entry.Value;
			return true;
		}
		enabled = false;
		return false;
	}

	/// <summary>Copy the switches in ordinal name order without exposing the backing dictionary.</summary>
	public IReadOnlyList<KeyValuePair<string, bool>> GetModules()
	{
		var result = new List<KeyValuePair<string, bool>>( modules );
		result.Sort( ( a, b ) => string.CompareOrdinal( a.Key, b.Key ) );
		return result.AsReadOnly();
	}

	/// <summary>Initial bank funds for new profiles. With Modules.Bank off it is added to <see cref="StartingCash"/> as the single balance.</summary>
	public int StartingBalance => values[nameof( StartingBalance )];
	/// <summary>Reward for a completed delivery.</summary>
	public int DeliveryPay => values[nameof( DeliveryPay )];
	/// <summary>Maximum props per owner.</summary>
	public int MaxProps => values[nameof( MaxProps )];
	/// <summary>Largest world-bounds edge, in metres, a newly spawned or pasted root may have. 0 = no limit (Protection enforces it).</summary>
	public int MaxPropSize => values[nameof( MaxPropSize )];
	/// <summary>Money charged per spawned or pasted root, cash first then bank. 0 = free (Protection charges it).</summary>
	public int PropSpawnCost => values[nameof( PropSpawnCost )];
	/// <summary>Signal wire links a player may have at once, counted on props they own. 0 turns wiring off (Protection enforces it).</summary>
	public int MaxWireLinks => values[nameof( MaxWireLinks )];
	/// <summary>How long disconnected owners retain props, in seconds.</summary>
	public int DisconnectGraceSeconds => values[nameof( DisconnectGraceSeconds )];

	/// <summary>Duration of a temporary prop share, in seconds.</summary>
	public int PropShareSeconds => values[nameof( PropShareSeconds )];
	/// <summary>Maximum simultaneous recipients per prop. Zero disables new shares.</summary>
	public int MaxPropRecipients => values[nameof( MaxPropRecipients )];

	/// <summary>Property ownership cap for new acquisitions. Lowering it never revokes existing titles.</summary>
	public int MaxProperties => values[nameof( MaxProperties )];

	/// <summary>Total held units allowed after a new shop purchase. Zero disables this cap. Existing items are retained.</summary>
	public int MaxInventoryUnits => values[nameof( MaxInventoryUnits )];

	/// <summary>Limit on distinct positive holdings when a shop purchase opens a new stack. Zero is unlimited.</summary>
	public int MaxInventoryStacks => values[nameof( MaxInventoryStacks )];

	/// <summary>Maximum units of one product after a new shop addition. Zero is unlimited. Existing excess is retained.</summary>
	public int MaxUnitsPerStack => values[nameof( MaxUnitsPerStack )];

	/// <summary>Limit new personal discard locks. Lowering the limit preserves existing locks and removals.</summary>
	public int MaxPersonalInventoryLocks => values[nameof( MaxPersonalInventoryLocks )];

	/// <summary>Maximum units in one new manual discard. Existing holdings and locks are unchanged.</summary>
	public int MaxDiscardUnitsPerAction => values[nameof( MaxDiscardUnitsPerAction )];

	internal object DiscardContinuity { get; private set; } = new();

	// Before publication only. The strict reduction already accounts for one diff row.
	internal void InheritDiscardContinuity( RpSettings previous )
	{
		if ( MaxDiscardUnitsPerAction < previous.MaxDiscardUnitsPerAction && previous.ChangesTo( this ).Count == 1 )
			DiscardContinuity = previous.DiscardContinuity;
	}

	public int AppearanceCooldownMilliseconds => values[nameof( AppearanceCooldownMilliseconds )];
	public int MaxGarageGrantsPerAdmission => values[nameof( MaxGarageGrantsPerAdmission )];
	public int MaxParkedVehicles => values[nameof( MaxParkedVehicles )];

	/// <summary>Whole percentage (0–100) of the recorded purchase price returned when an owner releases a property,
	/// rounded down. Zero means no refund. Server code only.</summary>
	public int PropertyRefundPercent => values[nameof( PropertyRefundPercent )];
	internal int ParkingLimit( int activeLimit ) => activeLimit < 0 ? MaxParkedVehicles : Math.Min( activeLimit, MaxParkedVehicles );

	/// <summary>Duration in seconds for a new civic ballot.</summary>
	public int VoteDurationSeconds => values[nameof( VoteDurationSeconds )];
	/// <summary>Minimum participation as a percentage of the eligible electorate.</summary>
	public int VoteQuorumPercent => values[nameof( VoteQuorumPercent )];
	/// <summary>Seconds the latest advisory poll result can be read. Zero disables result reads.</summary>
	public int VoteResultSeconds => values[nameof( VoteResultSeconds )];
	/// <summary>Opt in to browsing approved advisory proposals. Voting and player checks still apply.</summary>
	public bool ShowProposalDirectory { get; private set; }
	/// <summary>False (default): player builds can't be broken by damage (Protection enforces it; props tagged drn_breakable stay breakable). True: engine damage applies.</summary>
	public bool PropsTakeDamage { get; private set; }
	/// <summary>Advisory progress only. Hiding the directory suspends the configured target.</summary>
	public int ProposalSupportTarget => ShowProposalDirectory ? values[nameof( ProposalSupportTarget )] : 0;
	/// <summary>Longest accepted <see cref="ServerName"/>, after trimming.</summary>
	public const int ServerNameMaxLength = 48;
	/// <summary>Optional display name for this server, trimmed; null when unset or blank. Shown to players read-only.</summary>
	public string ServerName { get; private set; }

	// Trim, reject control characters and over-long names; blank means unset.
	private static string ReadServerName( JsonElement value )
	{
		if ( value.ValueKind == JsonValueKind.Null ) return null;
		if ( value.ValueKind != JsonValueKind.String ) throw new JsonException( "ServerName must be a string." );
		var name = value.GetString().Trim();
		if ( name.Length > ServerNameMaxLength )
			throw new JsonException( $"ServerName must be at most {ServerNameMaxLength} characters after trimming." );
		foreach ( var c in name )
			if ( char.IsControl( c ) ) throw new JsonException( "ServerName must not contain control characters or line breaks." );
		return name.Length == 0 ? null : name;
	}

	private string ModuleRestriction( string feature, params string[] required )
	{
		var missing = new List<string>();
		foreach ( var key in required )
			if ( !modules[key] ) missing.Add( "Modules." + key );
		return missing.Count == 0 ? null : $"{feature} unavailable. Enable {string.Join( " and ", missing )} to use this feature.";
	}

	private string ReportAndStaffRestriction() =>
		ModuleRestriction( "Reports and staff messages", "Characters", "Moderation" );

	private string ManualCustodyRestriction() =>
		ModuleRestriction( "Manual custody actions", "Characters", "Moderation", "Custody" );

	private const string ModerationScope =
		"\nReport submissions follow the report policy. Staff chat requires its own enabled policy and staff permission."
		+ "\nManual custody requires action-specific permission. These switches grant no roles and do not activate custody.";

	private string ModerationSwitches()
	{
		var messages = ReportAndStaffRestriction() ?? "Reports and staff chat · Characters and Moderation enabled.";
		var custody = ManualCustodyRestriction() ?? "Manual custody actions · Characters, Moderation and Custody enabled.";
		return $"{messages}\n{custody}";
	}

	internal string DescribeModeration() => $"Active moderation switches\n{ModerationSwitches()}" + ModerationScope;

	internal string DescribeModerationPreview( RpSettings active )
	{
		var baseline = active?.ModerationSwitches() ?? "No active snapshot to compare.";
		return $"Moderation policy dry run valid, not applied\nActive · {baseline}\nProposed · {ModerationSwitches()}"
			+ ModerationScope;
	}

	/// <summary>Explain feature-specific limits of this snapshot without changing independent switches.</summary>
	internal IReadOnlyList<string> DiagnoseModules( RpSettings previewFrom = null )
	{
		var notes = new List<string>();

		void Check( string feature, params string[] required )
		{
			if ( ModuleRestriction( feature, required ) is { } note ) notes.Add( note );
		}

		if ( modules["Appearance"] ) Check( "Clothing tints", "Characters" );
		if ( modules["Jobs"] )
		{
			Check( "Job selection and agendas", "Characters" );
			Check( "Courier deliveries and salary previews", "Characters", "Economy" );
		}
		if ( modules["JobSpawns"] ) Check( "Job spawn points", "Jobs", "Characters" );
		if ( modules["Economy"] ) Check( "Player transfers", "Characters" );
		if ( modules["Commerce"] ) Check( "Shop browsing and purchases", "Characters", "Economy", "Inventory" );
		if ( modules["Vehicles"] ) Check( "Vehicle listings", "Characters", "Commerce", "Economy" );
		if ( modules["Communication"] )
		{
			Check( "Proximity chat and noticeboard reads", "Characters" );
			Check( "Team chat (/team)", "Characters", "Jobs" );
		}
		if ( modules["Law"] ) Check( "Law enactment, reads and snapshots", "Characters" );
		// A preview reports a lost prerequisite once, even when Moderation itself is switched off.
		if ( ReportAndStaffRestriction() is { } messages )
		{
			if ( previewFrom is null )
			{
				if ( modules["Moderation"] ) notes.Add( messages );
			}
			else if ( previewFrom.ReportAndStaffRestriction() is null )
				notes.Add( messages + " This also blocks staff assistance requests." );
		}
		if ( modules["Custody"] && ManualCustodyRestriction() is { } custody ) notes.Add( custody );
		if ( modules["Inventory"] ) Check( "Inventory browsing", "Characters" );
		if ( modules["Voting"] ) Check( "Polls and elections", "Characters" );
		if ( modules["Property"] )
		{
			Check( "Property inspection", "Characters" );
			if ( MaxProperties == 0 )
				notes.Add( "New property reservations blocked. Raise MaxProperties above zero to allow capacity." );
		}
		if ( modules["Building"] )
		{
			Check( "New trusted builder grants", "Characters", "PropProtection" );
			if ( !modules["PropProtection"] )
				notes.Add( "MaxProps is inactive. Enable Modules.PropProtection to apply the server cap alongside sandbox limits." );
			else if ( MaxProps == 0 )
				notes.Add( "New props blocked by MaxProps. Raise it above zero to allow prop capacity." );
		}
		if ( modules["PropProtection"] && MaxPropRecipients == 0 )
			notes.Add( "New prop shares and trusted builder grants blocked. Raise MaxPropRecipients above zero to allow recipients." );

		return notes.AsReadOnly();
	}

	// Explain the resolved action separately from the configured module booleans.
	internal string DiscardRestriction()
	{
		if ( !modules["Characters"] || !modules["Inventory"] )
		{
			var missing = modules["Characters"] ? "Modules.Inventory"
				: modules["Inventory"] ? "Modules.Characters" : "Modules.Characters and Modules.Inventory";
			return $"Deliberate discard, inventory reads and protection controls unavailable. Enable {missing} for inventory access.";
		}
		return modules["InventoryDiscard"] ? null
			: "Deliberate discard disabled by Modules.InventoryDiscard. Inventory reads and protection controls remain available.";
	}

	// Keep only the first three ordinal IDs even for a large replacement list.
	private static string ProtectionSample( HashSet<string> source, HashSet<string> other, string heading )
	{
		const int limit = 3;
		var sample = new List<string>( limit );
		var count = 0;
		foreach ( var id in source )
		{
			if ( other.Contains( id ) ) continue;
			count++;
			var index = 0;
			while ( index < sample.Count && string.CompareOrdinal( sample[index], id ) < 0 ) index++;
			if ( index == limit ) continue;
			if ( sample.Count == limit ) sample.RemoveAt( limit - 1 );
			sample.Insert( index, id );
		}
		if ( count == 0 ) return "";
		var omitted = count > limit ? $" ({count - limit} omitted)" : "";
		return $" {heading} [{string.Join( ", ", sample )}]{omitted}.";
	}

	internal string DiscardProtectionPreview( RpSettings candidate )
	{
		var removed = ProtectionSample( nonDiscardableProducts, candidate.nonDiscardableProducts, "Server protection removed from" );
		var added = ProtectionSample( candidate.nonDiscardableProducts, nonDiscardableProducts, "Newly protected by server" );
		if ( removed.Length == 0 && added.Length == 0 ) return "";
		// PreviewCommand reports any disabled discard prerequisites alongside this advisory.
		return removed + added + " Personal locks are retained. Disabled modules still block discard.";
	}

	private static string InventoryLimit( int value ) => value == 0 ? "0 (unlimited)" : value.ToString();

	internal string InventoryTighteningTo( RpSettings candidate )
	{
		var tighter = new List<string>();
		foreach ( var key in new[] { nameof( MaxInventoryStacks ), nameof( MaxInventoryUnits ), nameof( MaxUnitsPerStack ) } )
		{
			var active = values[key];
			var next = candidate.values[key];
			if ( next > 0 && (active == 0 || next < active) )
				tighter.Add( active == 0 ? $"{key} (previously unlimited)" : key );
		}
		return tighter.Count == 0 ? null
			: $"Tighter limits on new shop additions for {string.Join( ", ", tighter )}. Existing items are retained, including excess stock.";
	}

	internal string DescribeInventoryDiscard( string id )
	{
		var rule = CanDiscardProduct( id ) ? "No server product restriction." : "Server protection blocks discard (NonDiscardableProducts).";
		var modules = DiscardRestriction() ?? "Deliberate discard enabled by module settings.";
		return $"Active discard policy · {id}\n{rule}\n{modules}"
			+ "\nPersonal session locks, catalog availability and player holdings are not checked.";
	}

	private const string InventoryAccessEnabled =
		"Inventory reads, personal locks and deliberate discard enabled. Protected stacks cannot be discarded.";

	private string InventoryPreviewRow() =>
		$"MaxInventoryUnits = {InventoryLimit( MaxInventoryUnits )} · MaxInventoryStacks = {InventoryLimit( MaxInventoryStacks )}"
		+ $" · MaxUnitsPerStack = {InventoryLimit( MaxUnitsPerStack )}"
		+ $"\nPersonal lock slots (MaxPersonalInventoryLocks) = {MaxPersonalInventoryLocks} · NonDiscardableProducts = {nonDiscardableProducts.Count}"
		+ $" · MaxDiscardUnitsPerAction = {MaxDiscardUnitsPerAction}\n"
		+ (DiscardRestriction() ?? InventoryAccessEnabled);

	internal string DescribeInventoryPreview( RpSettings active )
	{
		var baseline = active?.InventoryPreviewRow() ?? "No active snapshot to compare.";
		return $"Inventory policy dry run valid, not applied\nActive · {baseline}\nProposed · {InventoryPreviewRow()}"
			+ "\nCapacity limits apply to new shop additions. Lower limits retain existing holdings and personal locks.";
	}

	internal string DescribeInventory()
	{
		var restriction = DiscardRestriction();
		var access = restriction ?? InventoryAccessEnabled;
		return $"Active inventory policy\n{access}"
			+ $"\nTotal units (MaxInventoryUnits) = {InventoryLimit( MaxInventoryUnits )}"
			+ $"\nStacks (MaxInventoryStacks) = {InventoryLimit( MaxInventoryStacks )} · one per distinct product held"
			+ $"\nUnits per stack (MaxUnitsPerStack) = {InventoryLimit( MaxUnitsPerStack )}"
			+ $"\nPersonal locks (MaxPersonalInventoryLocks) = {MaxPersonalInventoryLocks} · NonDiscardableProducts = {nonDiscardableProducts.Count}"
			+ "\nCapacity limits apply to new shop additions. Lower limits retain excess items and existing locks."
			+ $"\nManual discard (MaxDiscardUnitsPerAction) = {MaxDiscardUnitsPerAction} {(MaxDiscardUnitsPerAction == 1 ? "unit" : "units")} per action"
			+ (restriction is null ? " · enabled" : " · disabled");
	}

	private const string ExistingGaragePasses = "Existing passes keep their original duration. Guests can still return passes and owners can revoke them while their sessions remain current.";

	private string GarageGrantPrerequisites() =>
		ModuleRestriction( "New guest driver grants", "Vehicles", "GarageGuestGrants",
			"Characters", "Economy", "Commerce", "PropProtection" );

	internal string GarageGrantRestriction()
	{
		var restriction = GarageGrantPrerequisites();
		if ( restriction is null && !modules["GarageTenMinutePasses"] )
			restriction = modules["GarageSessionPasses"]
				? "New guest driver grants limited to session or 2-minute passes. Modules.GarageTenMinutePasses is disabled."
				: "New guest driver grants limited to 2-minute passes. Modules.GarageSessionPasses and Modules.GarageTenMinutePasses are disabled.";
		else if ( restriction is null && !modules["GarageSessionPasses"] )
			restriction = "New guest driver grants limited to timed passes (2 or 10 minutes). Modules.GarageSessionPasses is disabled.";
		return restriction is null ? null : restriction + " " + ExistingGaragePasses;
	}

	private string GaragePreviewRow( int? activeLimit )
	{
		var enabled = GarageGrantPrerequisites() is null;
		var parking = activeLimit is int limit ? ParkingLimit( limit ).ToString() : MaxParkedVehicles == 0 ? "0" : "unknown";
		return $"New grants · 2-minute = {enabled}, 10-minute = {enabled && Enabled( "GarageTenMinutePasses" )}, session = {enabled && Enabled( "GarageSessionPasses" )}"
			+ $" · MaxGarageGrantsPerAdmission = {MaxGarageGrantsPerAdmission}"
			+ $" · MaxParkedVehicles = {MaxParkedVehicles} (ceiling after active limit = {parking})";
	}

	internal string DescribeGaragePreview( RpSettings active, int? activeLimit )
	{
		var baseline = active?.GaragePreviewRow( activeLimit ) ?? "No active snapshot to compare.";
		return $"Garage policy dry run valid, not applied\nActive · {baseline}\nProposed · {GaragePreviewRow( activeLimit )}"
			+ "\nThe grant cap counts successful new grants across all durations per owner admission. " + ExistingGaragePasses
			+ "\nThe parking ceiling limits new parking only. Parked vehicles are retained. Retrieval checks still apply.";
	}

	internal string DescribeGarage()
	{
		var grants = GarageGrantRestriction() ??
			"New guest driver grants permitted by policy for the session or for 2 or 10 minutes. " + ExistingGaragePasses;
		var parking = ModuleRestriction( "Parking and retrieval", "Vehicles", "Characters", "Economy", "Commerce", "PropProtection" )
			?? (MaxParkedVehicles == 0 ? "New parking disabled. Retrieval checks still apply."
				: "A lower active vehicle limit also caps parking.");
		return "Active garage policy · Ownership comes from scene assignments. This policy does not enable purchases."
			+ $"\n{grants}"
			+ (modules["GarageIncomingOptIn"]
				? "\nGarageIncomingOptIn = true. New passes default to declined until the recipient opts in this session."
				: "\nGarageIncomingOptIn = false. New passes default to allowed unless the recipient sets a preference.")
			+ $"\nMaxGarageGrantsPerAdmission = {MaxGarageGrantsPerAdmission} successful grants per owner admission across all durations. Returns and revocations do not refund grants."
			+ $"\nMaxParkedVehicles = {MaxParkedVehicles} per owner. {parking} Lowering the cap retains parked vehicles.";
	}

	internal string Summary()
	{
		var lines = new List<string> { "Active DarkRP settings" };
		foreach ( var field in values )
		{
			var value = field.Key is nameof( MaxInventoryUnits ) or nameof( MaxInventoryStacks ) or nameof( MaxUnitsPerStack )
				? InventoryLimit( field.Value ) : field.Value.ToString();
			lines.Add( $"{field.Key} = {value}" );
		}
		lines.Add( $"{nameof( ShowProposalDirectory )} = {ShowProposalDirectory}" );
		lines.Add( $"{nameof( PropsTakeDamage )} = {PropsTakeDamage}" );
		lines.Add( $"{nameof( StartingLoadoutEnabled )} = {StartingLoadoutEnabled}" );
		lines.Add( $"{nameof( StartingLoadout )} = [{string.Join( ", ", startingLoadout )}]" );
		lines.Add( $"NonDiscardableProducts = {nonDiscardableProducts.Count}" );
		// Optional and absent from the generated defaults, so it is listed only when set.
		if ( ServerName != null ) lines.Insert( 1, $"{nameof( ServerName )} = \"{ServerName}\"" );
		lines.Add( $"DisabledClothingHues = {DescribeDisabledHues()}" );
		// Optional and absent from the generated defaults, so it is listed only when set.
		if ( disabledVehicles.Count > 0 ) lines.Add( $"DisabledVehicles = [{string.Join( ", ", disabledVehicles )}]" );
		if ( addonValues.Count > 0 ) lines.Add( $"Addons = {DescribeAddonValues()}" );
		// Only a map file sets Atms; otherwise the map's built-in list applies and nothing is listed.
		if ( atms != null ) lines.Add( $"Atms = {atms.Count} (map file)" );
		foreach ( var module in modules )
			lines.Add( $"Modules.{module.Key} = {(module.Value ? "enabled" : "disabled")}" );
		if ( DiscardRestriction() is { } restriction ) lines.Add( restriction );
		if ( GarageGrantRestriction() is { } grants ) lines.Add( grants );
		return string.Join( "\n", lines );
	}

	internal List<string> ChangesTo( RpSettings candidate )
	{
		var changes = new List<string>();
		foreach ( var field in values )
		{
			var next = candidate.values[field.Key];
			if ( next != field.Value ) changes.Add( $"{field.Key} {field.Value} -> {next}" );
		}
		if ( ServerName != candidate.ServerName )
			changes.Add( $"{nameof( ServerName )} \"{ServerName ?? ""}\" -> \"{candidate.ServerName ?? ""}\"" );
		if ( ShowProposalDirectory != candidate.ShowProposalDirectory )
			changes.Add( $"{nameof( ShowProposalDirectory )} {ShowProposalDirectory} -> {candidate.ShowProposalDirectory}" );
		if ( PropsTakeDamage != candidate.PropsTakeDamage )
			changes.Add( $"{nameof( PropsTakeDamage )} {PropsTakeDamage} -> {candidate.PropsTakeDamage}" );
		if ( DescribeLoadout( this ) != DescribeLoadout( candidate ) )
			changes.Add( $"StartingLoadout {DescribeLoadout( this )} -> {DescribeLoadout( candidate )}" );
		if ( !SameAtms( atms, candidate.atms ) )
			changes.Add( $"Atms {DescribeAtms( atms )} -> {DescribeAtms( candidate.atms )}" );
		if ( !nonDiscardableProducts.SetEquals( candidate.nonDiscardableProducts ) )
		{
			var added = 0;
			foreach ( var id in candidate.nonDiscardableProducts )
				if ( !nonDiscardableProducts.Contains( id ) ) added++;
			var removed = nonDiscardableProducts.Count + added - candidate.nonDiscardableProducts.Count;
			changes.Add( $"NonDiscardableProducts added = {added}, removed = {removed}" );
		}
		if ( !disabledClothingHues.SetEquals( candidate.disabledClothingHues ) )
			changes.Add( $"DisabledClothingHues {DescribeDisabledHues()} -> {candidate.DescribeDisabledHues()}" );
		if ( !disabledVehicles.SetEquals( candidate.disabledVehicles ) )
			changes.Add( $"DisabledVehicles [{string.Join( ", ", disabledVehicles )}] -> [{string.Join( ", ", candidate.disabledVehicles )}]" );
		if ( !SameAddonValues( candidate ) )
			changes.Add( $"Addons [{DescribeAddonValues()}] -> [{candidate.DescribeAddonValues()}]" );
		foreach ( var module in modules )
		{
			var next = candidate.modules[module.Key];
			if ( next != module.Value ) changes.Add( $"Modules.{module.Key} {module.Value} -> {next}" );
		}
		return changes;
	}

	internal static string DefaultJson()
	{
		var defaults = new RpSettings();
		var fields = new Dictionary<string, object>();
		foreach ( var field in defaults.values ) fields.Add( field.Key, field.Value );
		fields.Add( nameof( ShowProposalDirectory ), defaults.ShowProposalDirectory );
		fields.Add( nameof( PropsTakeDamage ), defaults.PropsTakeDamage );
		fields.Add( nameof( StartingLoadoutEnabled ), defaults.StartingLoadoutEnabled );
		fields.Add( nameof( StartingLoadout ), defaults.startingLoadout );
		fields.Add( "NonDiscardableProducts", Array.Empty<string>() );
		fields.Add( "DisabledClothingHues", Array.Empty<string>() );
		fields.Add( "Modules", defaults.modules );
		return JsonSerializer.Serialize( fields, new JsonSerializerOptions { WriteIndented = true } );
	}

	private static IEnumerable<JsonProperty> Fields( JsonElement element, string path )
	{
		if ( element.ValueKind != JsonValueKind.Object ) throw new JsonException( $"{path} must be an object." );
		var seen = new HashSet<string>();
		foreach ( var field in element.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( $"Duplicate {path}.{field.Name}." );
			yield return field;
		}
	}

	internal static RpSettings Parse( string json )
	{
		var result = new RpSettings();
		Apply( result, json, mapLayer: false );
		return result;
	}

	/// <summary>
	/// Build a fresh candidate from defaults, operator JSON and one selected map document.
	/// A null map means no override. Invalid layers throw before a snapshot is returned.
	/// </summary>
	internal static RpSettings ForMap( string operatorJson, string mapJson )
	{
		var candidate = Parse( operatorJson );
		if ( mapJson is not null ) Apply( candidate, mapJson, mapLayer: true );
		return candidate;
	}

	private static void Apply( RpSettings result, string json, bool mapLayer )
	{
		using var document = JsonDocument.Parse( json );
		foreach ( var field in Fields( document.RootElement, "settings" ) )
		{
			if ( field.Name == nameof( ServerName ) )
			{
				// A map document may set its own name; a blank map name clears the operator name for that map.
				result.ServerName = ReadServerName( field.Value );
				continue;
			}

			if ( field.Name == nameof( StartingLoadoutEnabled ) )
			{
				if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
					throw new JsonException( "StartingLoadoutEnabled must be boolean." );
				result.StartingLoadoutEnabled = field.Value.GetBoolean();
				continue;
			}

			if ( field.Name == nameof( StartingLoadout ) )
			{
				// A map list replaces the operator list; [] means no starting weapons.
				result.startingLoadout = ReadStartingLoadout( field.Value );
				continue;
			}

			if ( field.Name == "Atms" )
			{
				// Map files only. A map list replaces the built-in default; [] means no ATMs on this map.
				result.atms = ReadAtms( field.Value, mapLayer );
				continue;
			}

			if ( field.Name == nameof( PropsTakeDamage ) )
			{
				if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
					throw new JsonException( "PropsTakeDamage must be boolean." );
				result.PropsTakeDamage = field.Value.GetBoolean();
				continue;
			}

			if ( field.Name == nameof( ShowProposalDirectory ) )
			{
				if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
					throw new JsonException( "ShowProposalDirectory must be boolean." );
				result.ShowProposalDirectory = field.Value.GetBoolean();
				continue;
			}

			if ( field.Name == "NonDiscardableProducts" )
			{
				if ( field.Value.ValueKind != JsonValueKind.Array )
					throw new JsonException( "NonDiscardableProducts must be an array of product IDs." );
				// Apply only builds unpublished candidates. A supplied map list replaces the base set.
				result.nonDiscardableProducts.Clear();
				foreach ( var entry in field.Value.EnumerateArray() )
				{
					var id = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
					if ( !AddonMetadata.ValidId( id ) || !result.nonDiscardableProducts.Add( id ) )
						throw new JsonException( "NonDiscardableProducts requires unique lowercase pack.product IDs." );
				}
				continue;
			}

			if ( field.Name == "Addons" )
			{
				// Per key: a map value replaces only the keys it names.
				ReadAddons( result, field.Value, mapLayer );
				continue;
			}

			if ( field.Name == "DisabledVehicles" )
			{
				// A map list replaces the operator list; [] enables every vehicle on that map.
				result.disabledVehicles = ReadDisabledVehicles( field.Value );
				continue;
			}

			if ( field.Name == "DisabledClothingHues" )
			{
				if ( field.Value.ValueKind != JsonValueKind.Array || field.Value.GetArrayLength() > clothingHues.Length )
					throw new JsonException( "DisabledClothingHues must be an array of up to six hue keys." );
				result.disabledClothingHues.Clear();
				foreach ( var entry in field.Value.EnumerateArray() )
				{
					var key = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
					if ( !Array.Exists( clothingHues, hue => hue.Key == key ) || !result.disabledClothingHues.Add( key ) )
						throw new JsonException( "DisabledClothingHues requires unique, exact clothing hue keys." );
				}
				continue;
			}

			if ( field.Name == "Modules" )
			{
				foreach ( var entry in Fields( field.Value, "Modules" ) )
				{
					if ( !result.modules.ContainsKey( entry.Name ) )
						throw new JsonException( $"Unknown module {entry.Name}." );
					if ( entry.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
						throw new JsonException( $"Modules.{entry.Name} must be boolean." );
					result.modules[entry.Name] = entry.Value.GetBoolean();
				}
				continue;
			}

			if ( !Rules.TryGetValue( field.Name, out var rule ) ) throw new JsonException( $"Unknown setting {field.Name}." );
			if ( field.Value.ValueKind != JsonValueKind.Number || !field.Value.TryGetInt32( out var number )
				|| number < rule.Min || number > rule.Max )
				throw new JsonException( $"{field.Name} must be an integer from {rule.Min} to {rule.Max}." );
			if ( field.Name == nameof( ProposalSupportTarget ) && number == 1 )
				throw new JsonException( "ProposalSupportTarget must be zero or an integer from 2 to 64." );
			result.values[field.Name] = number;
		}
	}
}
