using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server admission limits and personal status visibility for session reports. Grants no staff capabilities.</summary>
internal sealed class ReportPolicy
{
	internal static ReportPolicy Defaults { get; } = new();

	private ReportPolicy() { }

	internal bool Enabled { get; private set; } = true;
	internal bool ShowMyReports { get; private set; } = true;
	private bool allowHelpUpdates = true;
	/// <summary>Permit reporters to update whether they still need help on their own open reports.</summary>
	internal bool AllowHelpUpdates => Enabled && ShowMyReports && allowHelpUpdates;
	private bool allowWithdrawal = true;
	/// <summary>Permit personal withdrawal subject to the host's ownership and claim checks.</summary>
	internal bool AllowWithdrawal => Enabled && ShowMyReports && allowWithdrawal;
	private bool? allowClarifications;
	/// <summary>Gate new staff requests and author clarifications without hiding existing answers.</summary>
	internal bool AllowClarifications => Enabled && ShowMyReports && (allowClarifications ?? true);
	internal string ClarificationStatus => allowClarifications.HasValue ? $", AllowClarifications = {AllowClarifications}" : "";
	/// <summary>Permit authorized reviewers to opt in for this session. Grants no access or subscription.</summary>
	internal bool AllowStaffQueueAlerts { get; private set; } = true;
	private bool? allowStaffGuidance;
	/// <summary>Permit guidance on claimed reports. The host still checks the claim and staff permissions.</summary>
	internal bool AllowStaffGuidance => Enabled && ShowMyReports && (allowStaffGuidance ?? true);
	internal bool HasExplicitGuidance => allowStaffGuidance.HasValue;
	internal string GuidanceStatus
	{
		get
		{
			if ( !allowStaffGuidance.HasValue ) return "";
			var status = $", AllowStaffGuidance = {AllowStaffGuidance}";
			if ( !allowStaffGuidance.Value || AllowStaffGuidance ) return status;
			var missing = !Enabled && !ShowMyReports ? "Enabled and ShowMyReports"
				: !Enabled ? "Enabled" : "ShowMyReports";
			return status + $" (configured True, requires {missing})";
		}
	}
	private bool showReportWait = true;
	internal bool ShowReportWait => ShowMyReports && showReportWait;
	/// <summary>Seconds captured for each new staff claim. Zero leaves the claim without a deadline.</summary>
	internal int ClaimLifetimeSeconds { get; private set; }
	private bool? allowClaimRenewal;
	/// <summary>Current opt-in only. The host verifies the reviewer and the existing timed claim.</summary>
	internal bool AllowClaimRenewal => Enabled && ClaimLifetimeSeconds > 0 && allowClaimRenewal == true;
	internal string RenewalStatus()
	{
		if ( !allowClaimRenewal.HasValue && ClaimLifetimeSeconds == 0 ) return "";
		if ( allowClaimRenewal != true ) return ", AllowClaimRenewal = False (opt-in off)";
		if ( AllowClaimRenewal )
			return ", AllowClaimRenewal = True. Reviewers may renew their own active timed claim once. Expired claims cannot be renewed.";
		var missing = !Enabled && ClaimLifetimeSeconds == 0 ? "Enabled = True and ClaimLifetimeSeconds > 0"
			: !Enabled ? "Enabled = True" : "ClaimLifetimeSeconds > 0";
		return $", AllowClaimRenewal = False (unavailable, requires {missing})";
	}
	/// <summary>Concurrent claims per reviewer. Zero leaves new claims uncapped by reviewer workload.</summary>
	internal int MaxClaimsPerStaff { get; private set; }
	internal int CooldownSeconds { get; private set; } = 30;
	internal int PerReporter { get; private set; } = 3;
	private bool? oneOpenPerTarget;
	/// <summary>Limit new submissions to one open case per reporting and reported account pair.</summary>
	internal bool OneOpenPerTarget => Enabled && oneOpenPerTarget == true;
	internal string TargetLimitStatus => oneOpenPerTarget.HasValue ? $", OneOpenPerTarget = {OneOpenPerTarget}" : "";
	internal int Capacity { get; private set; } = 128;

	/// <summary>Check current counts after pruning expired cooldowns. Does not reserve a slot.</summary>
	internal bool HasRoom( int reporterOpen, int totalOpen, int activeCooldowns ) =>
		Enabled && reporterOpen >= 0 && reporterOpen <= totalOpen && reporterOpen < PerReporter
		&& totalOpen < Capacity && activeCooldowns >= 0 && activeCooldowns < Capacity;

	private static bool ReadBoolean( JsonProperty field )
	{
		if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
			throw new JsonException( $"{field.Name} must be a boolean." );
		return field.Value.GetBoolean();
	}

	internal static ReportPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a report policy object." );

		var candidate = new ReportPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate report policy field." );
			switch ( field.Name )
			{
				case nameof( Enabled ): candidate.Enabled = ReadBoolean( field ); break;
				case nameof( ShowMyReports ): candidate.ShowMyReports = ReadBoolean( field ); break;
				case nameof( ShowReportWait ): candidate.showReportWait = ReadBoolean( field ); break;
				case nameof( AllowHelpUpdates ): candidate.allowHelpUpdates = ReadBoolean( field ); break;
				case nameof( AllowWithdrawal ): candidate.allowWithdrawal = ReadBoolean( field ); break;
				case nameof( AllowClarifications ): candidate.allowClarifications = ReadBoolean( field ); break;
				case nameof( AllowStaffQueueAlerts ): candidate.AllowStaffQueueAlerts = ReadBoolean( field ); break;
				case nameof( AllowStaffGuidance ): candidate.allowStaffGuidance = ReadBoolean( field ); break;
				case nameof( ClaimLifetimeSeconds ):
					candidate.ClaimLifetimeSeconds = PolicyValidation.Integer( field, 0, 86_400 );
					if ( candidate.ClaimLifetimeSeconds is > 0 and < 60 )
						throw new JsonException( "ClaimLifetimeSeconds must be zero or an integer from 60 to 86400." );
					break;
				case nameof( AllowClaimRenewal ): candidate.allowClaimRenewal = ReadBoolean( field ); break;
				case nameof( MaxClaimsPerStaff ): candidate.MaxClaimsPerStaff = PolicyValidation.Integer( field, 0, 1024 ); break;
				case nameof( CooldownSeconds ): candidate.CooldownSeconds = PolicyValidation.Integer( field, 1, 3600 ); break;
				case nameof( PerReporter ): candidate.PerReporter = PolicyValidation.Integer( field, 1, 128 ); break;
				case nameof( OneOpenPerTarget ): candidate.oneOpenPerTarget = ReadBoolean( field ); break;
				case nameof( Capacity ): candidate.Capacity = PolicyValidation.Integer( field, 1, 1024 ); break;
				default: throw new JsonException( "Unknown report policy field." );
			}
		}
		if ( candidate.PerReporter > candidate.Capacity )
			throw new JsonException( "PerReporter cannot exceed Capacity." );
		return candidate;
	}
}

/// <summary>Game-thread server policy store. Does not change session reports or confer authority.</summary>
internal sealed class ReportConfig
{
	internal const string Path = "darkrp/report-policy.json";

	internal ReportPolicy Current { get; private set; } = ReportPolicy.Defaults;

	// Keep the last diagnostic and immutable policy together, without retaining the scene or queue.
	private static readonly WeakReference<Scene> statusScene = new( null );
	private static string lastStatus;
	private static ReportPolicy statusPolicy;

	internal static string Status => statusScene.TryGetTarget( out var scene )
		&& ReferenceEquals( scene, Game.ActiveScene ) && scene.IsValid() && !scene.IsDestroyed ? lastStatus : null;

	/// <summary>Replace the full snapshot only after successful validation. Use {} to reset.</summary>
	internal bool TryReload( out string error )
	{
		var scene = Game.ActiveScene;
		var accepted = TryLoadPolicy( out error );
		if ( ReferenceEquals( scene, Game.ActiveScene ) )
		{
			statusScene.SetTarget( scene );
			statusPolicy = Current;
			var outcome = accepted ? "loaded" : "rejected, retained " + (Current == ReportPolicy.Defaults ? "defaults" : "previous policy");
			lastStatus = $"Report policy reload ({outcome}) — {Describe( Current )}";
		}
		return accepted;
	}

	private static string Describe( ReportPolicy policy, bool preview = false ) =>
		$"ShowMyReports = {policy.ShowMyReports}, AllowHelpUpdates = {policy.AllowHelpUpdates}, AllowWithdrawal = {policy.AllowWithdrawal}"
		+ policy.ClarificationStatus + (preview ? policy.GuidanceStatus : "") + policy.TargetLimitStatus + policy.RenewalStatus()
		+ $"\nReport admission — Enabled = {policy.Enabled}, CooldownSeconds = {policy.CooldownSeconds}, PerReporter = {policy.PerReporter}, Capacity = {policy.Capacity}."
		+ (!policy.Enabled ? " New submissions are disabled. Existing cases remain open." : "")
		+ (!policy.ShowMyReports ? " Personal lookup is hidden." : "")
		+ (!policy.Enabled || !policy.ShowMyReports
			? " Help updates, withdrawal, clarifications and staff guidance are unavailable."
			: "")
		+ (policy.OneOpenPerTarget && !policy.ShowMyReports
			? "\nDuplicate reports are refused without a new receipt. Authorized staff can check the existing case with rp_reports."
			: "");

	// Missing is distinct from a valid {} reset and from an unreadable file.
	private static ReportPolicy ReadCandidate()
	{
		var data = FileSystem.Data;
		if ( !data.FileExists( Path ) ) return null;
		var json = data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable report policy file." );
		return ReportPolicy.Parse( json );
	}

	private static string PreviewClaims( ReportPolicy candidate )
	{
		var seconds = candidate.ClaimLifetimeSeconds;
		var limit = candidate.MaxClaimsPerStaff;
		if ( seconds == 0 && limit == 0 ) return "";
		var lifetime = seconds == 0 ? "0 (no expiry)" : $"{seconds} seconds";
		var simultaneous = limit == 0 ? "0 (unlimited)" : $"{limit}";
		return $"\nNew staff claims — ClaimLifetimeSeconds = {lifetime}, MaxClaimsPerStaff = {simultaneous}."
			+ " Existing claims keep their assignments and deadlines.";
	}

	private static string PreviewRestrictions( ReportPolicy candidate )
	{
		if ( Status is null || statusPolicy is not { } active ) return "";
		var changes = new List<string>();
		if ( active.Enabled && !candidate.Enabled ) changes.Add( "Enabled True -> False" );
		if ( active.Enabled && candidate.Enabled )
		{
			if ( candidate.CooldownSeconds > active.CooldownSeconds )
				changes.Add( $"CooldownSeconds {active.CooldownSeconds} -> {candidate.CooldownSeconds}" );
			if ( candidate.PerReporter < active.PerReporter )
				changes.Add( $"PerReporter {active.PerReporter} -> {candidate.PerReporter}" );
			if ( candidate.Capacity < active.Capacity )
				changes.Add( $"Capacity {active.Capacity} -> {candidate.Capacity}" );
		}
		if ( active.ShowMyReports && !candidate.ShowMyReports ) changes.Add( "ShowMyReports True -> False" );
		if ( active.AllowWithdrawal && !candidate.AllowWithdrawal ) changes.Add( "AllowWithdrawal True -> False" );
		// With both fields omitted, the existing dependency warning already explains the loss.
		if ( active.AllowStaffGuidance && !candidate.AllowStaffGuidance
			&& (active.HasExplicitGuidance || candidate.HasExplicitGuidance) )
			changes.Add( "AllowStaffGuidance True -> False" );
		// Staff can still claim open reports when new submissions are disabled.
		if ( candidate.MaxClaimsPerStaff > 0 && (active.MaxClaimsPerStaff == 0 || candidate.MaxClaimsPerStaff < active.MaxClaimsPerStaff) )
			changes.Add( $"MaxClaimsPerStaff {active.MaxClaimsPerStaff} -> {candidate.MaxClaimsPerStaff}" );
		if ( candidate.ClaimLifetimeSeconds > 0 )
		{
			if ( active.ClaimLifetimeSeconds == 0 )
				changes.Add( $"New claims become timed (ClaimLifetimeSeconds 0 -> {candidate.ClaimLifetimeSeconds})" );
			else if ( candidate.ClaimLifetimeSeconds < active.ClaimLifetimeSeconds )
				changes.Add( $"ClaimLifetimeSeconds {active.ClaimLifetimeSeconds} -> {candidate.ClaimLifetimeSeconds}" );
		}
		return changes.Count == 0 ? "" : "\nTighter report policy — " + string.Join( ", ", changes ) + ".";
	}

	internal static string Preview()
	{
		try
		{
			var candidate = ReadCandidate();
			if ( candidate != null )
				return $"Report policy dry run valid, not applied — {Describe( candidate, preview: true )}"
					+ PreviewClaims( candidate ) + PreviewRestrictions( candidate );
			if ( Status != null && statusPolicy != ReportPolicy.Defaults )
				return $"Missing {Path}. Reload would be rejected. Use {{}} to restore defaults.";
			return $"Missing {Path}. Defaults would apply — {Describe( ReportPolicy.Defaults )}";
		}
		catch ( JsonException )
		{
			return $"Invalid {Path}. Check JSON syntax, duplicate fields, names, types and limits. No changes applied.";
		}
		catch ( Exception )
		{
			return $"Cannot read {Path}. No changes applied.";
		}
	}

	private bool TryLoadPolicy( out string error )
	{
		try
		{
			var candidate = ReadCandidate();
			if ( candidate == null )
			{
				if ( Current != ReportPolicy.Defaults )
					throw new InvalidOperationException( "Missing report policy file. Use {} to restore defaults." );
				error = null;
				return true;
			}

			Current = candidate;
			error = null;
			return true;
		}
		catch ( Exception exception )
		{
			error = $"Cannot load {Path}. {exception.Message}";
			return false;
		}
	}
}

public static partial class RpConfig
{
	static partial void DiagnoseReports()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !Game.ActiveScene.IsValid() || Game.ActiveScene.IsDestroyed ) return;
		Log.Info( ReportConfig.Preview() );
	}

	static partial void AppendReportStatus( ref string summary )
	{
		if ( ReportConfig.Status is { } status ) summary += $"\n{status}";
	}
}
