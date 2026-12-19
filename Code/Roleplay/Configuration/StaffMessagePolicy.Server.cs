using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server-only staff message limits. No role grants, recipient selection or delivery.</summary>
internal sealed class StaffMessagePolicy
{
	internal static StaffMessagePolicy Defaults { get; } = new();

	private StaffMessagePolicy() { }

	internal bool Enabled { get; private set; } = false;
	private bool allowReviewRequests = true;
	internal bool AllowReviewRequests => Enabled && allowReviewRequests;
	internal int MaxMessageLength { get; private set; } = 240;
	internal int MessageCooldownMilliseconds { get; private set; } = 3000;

	/// <summary>Use server-measured elapsed time for this sender. Null means no prior accepted send.</summary>
	internal bool CanSend( string text, double? elapsedMilliseconds ) =>
		Enabled && PolicyValidation.Plain( text, 1, MaxMessageLength )
		&& (elapsedMilliseconds is not double elapsed
			|| (double.IsFinite( elapsed ) && elapsed >= MessageCooldownMilliseconds));

	internal static StaffMessagePolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a staff message policy object." );

		var candidate = new StaffMessagePolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate staff message policy field." );
			switch ( field.Name )
			{
				case nameof( Enabled ):
				case nameof( AllowReviewRequests ):
					if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
						throw new JsonException( $"{field.Name} must be a boolean." );
					if ( field.Name == nameof( Enabled ) ) candidate.Enabled = field.Value.GetBoolean();
					else candidate.allowReviewRequests = field.Value.GetBoolean();
					break;
				case nameof( MaxMessageLength ):
					candidate.MaxMessageLength = PolicyValidation.Integer( field, 1, 512 );
					break;
				case nameof( MessageCooldownMilliseconds ):
					candidate.MessageCooldownMilliseconds = PolicyValidation.Integer( field, 500, 60000 );
					break;
				default: throw new JsonException( "Unknown staff message policy field." );
			}
		}
		return candidate;
	}
}

/// <summary>Game-thread server policy store. Does not change staff roles or confer authority.</summary>
internal sealed class StaffMessageConfig
{
	internal const string Path = "darkrp/staff-messages.json";

	internal StaffMessagePolicy Current { get; private set; } = StaffMessagePolicy.Defaults;

	private static StaffMessagePolicy ReadCandidate()
	{
		var data = FileSystem.Data;
		if ( !data.FileExists( Path ) ) return null;
		var json = data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable staff message policy file." );
		return StaffMessagePolicy.Parse( json );
	}

	private static string Compare( StaffMessagePolicy active, StaffMessagePolicy proposed )
	{
		if ( active is null ) return "\nComparison pending. No loaded staff message policy.";
		var changes = new List<string>();
		void Add( string key, object before, object after )
		{
			if ( !Equals( before, after ) ) changes.Add( $"{key} {before} -> {after}" );
		}
		Add( nameof( active.Enabled ), active.Enabled, proposed.Enabled );
		Add( nameof( active.AllowReviewRequests ), active.AllowReviewRequests, proposed.AllowReviewRequests );
		Add( nameof( active.MaxMessageLength ), active.MaxMessageLength, proposed.MaxMessageLength );
		Add( nameof( active.MessageCooldownMilliseconds ), active.MessageCooldownMilliseconds, proposed.MessageCooldownMilliseconds );
		if ( changes.Count == 0 ) return "\nNo effective staff message policy changes.";
		var warning = "";
		if ( proposed.MaxMessageLength < active.MaxMessageLength )
		{
			warning = $"\nWarning — lower staff message limit. Length {active.MaxMessageLength} -> {proposed.MaxMessageLength} UTF-16 code units, "
				+ $"cooldown {active.MessageCooldownMilliseconds} -> {proposed.MessageCooldownMilliseconds} ms.";
			if ( !active.Enabled ) warning += " Current limits are inactive because messaging is disabled.";
			warning += proposed.Enabled
				? " Longer submissions would be rejected without truncation."
				: " Proposed limits are inactive because messaging would be disabled.";
		}
		return warning + "\nActive to proposed — " + string.Join( ", ", changes ) + ".";
	}

	internal static string Preview( StaffMessagePolicy active )
	{
		try
		{
			var policy = ReadCandidate();
			if ( policy is null && active != null && active != StaffMessagePolicy.Defaults )
				return $"Missing {Path}. Reload would be rejected. Use {{}} to restore defaults.";
			var outcome = policy is null ? $"Missing {Path}. Defaults would apply" : "Staff message policy dry run valid, not applied";
			policy ??= StaffMessagePolicy.Defaults;
			return $"{outcome} — Enabled = {policy.Enabled}, AllowReviewRequests = {policy.AllowReviewRequests}, "
				+ $"MaxMessageLength = {policy.MaxMessageLength}, MessageCooldownMilliseconds = {policy.MessageCooldownMilliseconds}."
				+ Compare( active, policy );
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

	/// <summary>Replace the full snapshot only after successful validation. Use {} to reset.</summary>
	internal bool TryReload( out string error )
	{
		try
		{
			var candidate = ReadCandidate();
			if ( candidate is null )
			{
				if ( Current != StaffMessagePolicy.Defaults )
					throw new InvalidOperationException( "Missing staff message policy file. Use {} to restore defaults." );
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
	static partial void ReadActiveStaffMessagePolicy( ref StaffMessagePolicy active );

	static partial void DiagnoseStaffMessages()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !Game.ActiveScene.IsValid() || Game.ActiveScene.IsDestroyed ) return;
		StaffMessagePolicy active = null;
		ReadActiveStaffMessagePolicy( ref active );
		Log.Info( StaffMessageConfig.Preview( active ) );
	}
}
