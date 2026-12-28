using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Validated event settings only. Loading a policy never starts an event.</summary>
internal sealed class CityEventConfig
{
	internal const string Path = "darkrp/city-event.json";

	private sealed record Snapshot( bool Enabled, int DurationSeconds, int MaxAttendees, int WaitlistCapacity,
		bool AllowVolunteerDraw, int MinimumVolunteers,
		string Message, string FrenchMessage, string Venue, string FrenchVenue, bool NotifyPromotions = false, int SignupSeconds = 0 );
	private static readonly Snapshot defaults = new( false, 600, 0, 0, false, 1, string.Empty, null, null, null );
	private Snapshot current;

	internal bool Enabled => (current ?? defaults).Enabled;
	internal int DurationSeconds => (current ?? defaults).DurationSeconds;
	internal int SignupSeconds => (current ?? defaults).SignupSeconds;
	internal int MaxAttendees => (current ?? defaults).MaxAttendees;
	internal int WaitlistCapacity => (current ?? defaults).WaitlistCapacity;
	internal bool NotifyPromotions => (current ?? defaults).NotifyPromotions;
	internal bool AllowVolunteerDraw => (current ?? defaults).AllowVolunteerDraw;
	internal int MinimumVolunteers => (current ?? defaults).MinimumVolunteers;
	internal string Message => (current ?? defaults).Message;
	internal string FrenchMessage => current?.FrenchMessage ?? string.Empty;
	internal string Venue => current?.Venue;
	internal string FrenchVenue => current?.FrenchVenue;
	internal string GetVenue( bool french ) => french ? FrenchVenue ?? Venue : Venue;
	internal string GetMessage( bool french ) => french && current?.FrenchMessage is string text ? text : Message;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( current is not null )
				{
					error = $"Missing {Path}. Use {{}} to restore disabled defaults.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use Enabled, NotifyPromotions and AllowVolunteerDraw (booleans), DurationSeconds (integer 30 to 7200), SignupSeconds (integer 0 to 7199), MaxAttendees and WaitlistCapacity (integers 0 to 64), Message and optional FrenchMessage (one plain line of 1 to 160 characters each). Enabled events require Message. A waitlist or volunteer draw requires positive MaxAttendees. Set MinimumVolunteers (integer 1 to MaxAttendees) only with AllowVolunteerDraw true. Optional Venue and FrenchVenue each take one plain line of 1 to 80 characters. FrenchVenue requires Venue.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			bool? allowVolunteerDraw = null;
			bool? notifyPromotions = null;
			int? minimumVolunteers = null;
			int? duration = null;
			int? signup = null;
			int? maxAttendees = null;
			int? waitlistCapacity = null;
			string message = null;
			string french = null;
			string venue = null;
			string frenchVenue = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( NotifyPromotions ) when !notifyPromotions.HasValue:
						notifyPromotions = field.Value.GetBoolean();
						break;
					case nameof( AllowVolunteerDraw ) when !allowVolunteerDraw.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						allowVolunteerDraw = field.Value.GetBoolean();
						break;
					case nameof( MinimumVolunteers ) when !minimumVolunteers.HasValue:
						minimumVolunteers = PolicyValidation.Integer( field, 1, 64 );
						break;
					case nameof( SignupSeconds ) when !signup.HasValue:
						signup = PolicyValidation.Integer( field, 0, 7199 );
						break;
					case nameof( DurationSeconds ) when !duration.HasValue:
						duration = PolicyValidation.Integer( field, 30, 7200 );
						break;
					case nameof( MaxAttendees ) when !maxAttendees.HasValue:
						maxAttendees = PolicyValidation.Integer( field, 0, 64 );
						break;
					case nameof( WaitlistCapacity ) when !waitlistCapacity.HasValue:
						waitlistCapacity = PolicyValidation.Integer( field, 0, 64 );
						break;
					case nameof( Message ) when message is null:
						message = ReadText( field, 160 );
						break;
					case nameof( FrenchMessage ) when french is null:
						french = ReadText( field, 160 );
						break;
					case nameof( Venue ) when venue is null:
						venue = ReadText( field, 80 );
						break;
					case nameof( FrenchVenue ) when frenchVenue is null:
						frenchVenue = ReadText( field, 80 );
						break;
					default:
						return false;
				}
			}

			if ( enabled == true && message is null ) return false;
			if ( frenchVenue is not null && venue is null ) return false;
			var candidate = new Snapshot( enabled ?? defaults.Enabled, duration ?? defaults.DurationSeconds,
				maxAttendees ?? defaults.MaxAttendees, waitlistCapacity ?? defaults.WaitlistCapacity,
				allowVolunteerDraw ?? defaults.AllowVolunteerDraw, minimumVolunteers ?? defaults.MinimumVolunteers,
				message ?? defaults.Message, french, venue, frenchVenue, notifyPromotions ?? defaults.NotifyPromotions,
				signup ?? defaults.SignupSeconds );
			if ( candidate.SignupSeconds > 0 && (candidate.MaxAttendees == 0 || candidate.SignupSeconds >= candidate.DurationSeconds) )
			{
				error = $"Invalid {Path}. Positive SignupSeconds requires positive MaxAttendees and must be less than DurationSeconds.";
				return false;
			}
			if ( candidate.NotifyPromotions && candidate.WaitlistCapacity == 0 )
			{
				error = $"Invalid {Path}. NotifyPromotions requires positive WaitlistCapacity.";
				return false;
			}
			if ( candidate.MaxAttendees == 0 && (candidate.WaitlistCapacity > 0 || candidate.AllowVolunteerDraw) ) return false;
			if ( minimumVolunteers.HasValue && (!candidate.AllowVolunteerDraw || candidate.MinimumVolunteers > candidate.MaxAttendees) )
				return false;
			current = candidate;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

	private static string ReadText( JsonProperty field, int maximum )
	{
		var text = field.Value.GetString();
		if ( !PolicyValidation.Plain( text, 1, maximum ) ) throw new JsonException( "Invalid city event text." );
		return text;
	}
}
