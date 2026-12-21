using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Client side of processing at a station (P-11, Server 590b6623): what the open station screen shows and the one place
/// that sends GameManager.RequestProcessStart / RequestProcessCancel and reads GameManager.ProcessUpdate. The host decides
/// everything (recipe, station, range, job, inputs, timing); this only asks and shows the answer in short English lines.
/// </summary>
internal static class DrnProcessing
{
	/// <summary>Seconds to wait for an answer before saying the server didn't answer.</summary>
	private const double AnswerSeconds = 8;

	/// <summary>The station the screen is open on (its object id), or empty.</summary>
	internal static Guid Station { get; private set; }
	/// <summary>The station's kind ("workbench", "stove").</summary>
	internal static string Kind { get; private set; } = "";
	/// <summary>The recipes the host listed for this station's kind.</summary>
	internal static IReadOnlyList<DrnRecipe> Recipes { get; private set; } = Array.Empty<DrnRecipe>();
	/// <summary>Recipe ids the host marked as for other jobs.</summary>
	internal static IReadOnlySet<string> Locked { get; private set; } = new HashSet<string>();

	/// <summary>The running recipe id, or empty.</summary>
	internal static string Running { get; private set; } = "";
	internal static string RunningOutput { get; private set; } = "";
	internal static int RunningUnits { get; private set; }
	private static double runningStart, runningEnd;

	/// <summary>A start or cancel is waiting for the host.</summary>
	internal static bool Busy => pending != Guid.Empty;
	/// <summary>The waiting request is a cancel.</summary>
	internal static bool Cancelling => Busy && pendingCancel;
	/// <summary>The request waiting for the host, or empty.</summary>
	internal static Guid Pending => pending;
	private static Guid pending;
	private static bool pendingCancel;
	private static double pendingDeadline;

	/// <summary>The last outcome line, and whether it is good news.</summary>
	internal static string Note { get; private set; } = "";
	internal static DrnBadge.Tone NoteTone { get; private set; }

	/// <summary>Bumps on every change, for BuildHash.</summary>
	internal static int Generation { get; private set; }

	/// <summary>0..1 while a recipe runs.</summary>
	internal static float Progress =>
		Running.Length == 0 || runningEnd <= runningStart ? 0f
		: (float)Math.Clamp( (RealTime.NowDouble - runningStart) / (runningEnd - runningStart), 0, 1 );

	/// <summary>Whole seconds left while a recipe runs.</summary>
	internal static int SecondsLeft => Running.Length == 0 ? 0 : (int)Math.Ceiling( Math.Max( 0, runningEnd - RealTime.NowDouble ) );

	/// <summary>The listed recipe with this id, or null.</summary>
	internal static DrnRecipe Recipe( string id ) => Recipes.FirstOrDefault( x => x?.Id == id );

	/// <summary>
	/// Show a station: called when the host accepts Use on it. <paramref name="runningRecipe"/> and
	/// <paramref name="secondsLeft"/> name a process already running for this player, so reopening keeps the progress bar.
	/// </summary>
	internal static void Show( Guid station, string kind, IReadOnlyList<DrnRecipe> recipes, IEnumerable<string> locked,
		string runningRecipe = "", string output = "", int units = 0, float secondsLeft = 0 )
	{
		Subscribe();
		if ( station != Station ) { Note = ""; pending = Guid.Empty; }
		Station = station;
		Kind = kind ?? "";
		Recipes = recipes?.Where( x => x is not null ).ToList() ?? new List<DrnRecipe>();
		Locked = new HashSet<string>( locked ?? Array.Empty<string>(), StringComparer.Ordinal );
		if ( !string.IsNullOrEmpty( runningRecipe ) && secondsLeft > 0 ) Run( runningRecipe, output, units, secondsLeft );
		else if ( string.IsNullOrEmpty( runningRecipe ) ) Running = "";
		Generation++;
	}

	/// <summary>Forget the station (the screen closed). A running process keeps running on the host.</summary>
	internal static void Hide()
	{
		Station = Guid.Empty;
		Generation++;
	}

	/// <summary>Ask the host to start <paramref name="recipe"/> at the open station.</summary>
	internal static bool Start( DrnRecipe recipe )
	{
		if ( recipe is null || Station == Guid.Empty || Busy || Running.Length > 0 ) return false;
		Subscribe();
		var request = Guid.NewGuid();
		// Record before sending: a local host answers inside the call.
		Wait( request, false );
		if ( GameManager.RequestProcessStart( request, recipe.Id, Station ) ) return true;
		pending = Guid.Empty;
		Say( "Processing is unavailable right now.", DrnBadge.Tone.Danger );
		return false;
	}

	/// <summary>Ask the host to cancel the running process; its inputs come back.</summary>
	internal static bool Cancel()
	{
		if ( Running.Length == 0 || Busy ) return false;
		Subscribe();
		var request = Guid.NewGuid();
		Wait( request, true );
		if ( GameManager.RequestProcessCancel( request ) ) return true;
		pending = Guid.Empty;
		Say( "Processing is unavailable right now.", DrnBadge.Tone.Danger );
		return false;
	}

	/// <summary>Call every frame while the screen is open: times out a lost request.</summary>
	internal static void Tick()
	{
		if ( Busy && RealTime.NowDouble > pendingDeadline )
		{
			pending = Guid.Empty;
			Say( "The server didn't answer. Try again.", DrnBadge.Tone.Danger );
		}
		// The host's Finished or Refunded closes a run; past its end with no word, just stop counting.
	}

	/// <summary>Show a refusal that came without a request of ours (the station open was refused while the screen is up).</summary>
	internal static void Refuse( DrnProcessRefusal code ) => Say( Reason( code ), DrnBadge.Tone.Danger );

	/// <summary>"For Medic" for a job-gated recipe (the host decides with WrongJob), else "".</summary>
	internal static string JobsLine( DrnRecipe recipe )
	{
		if ( recipe?.Jobs is not { Count: > 0 } jobs ) return "";
		static string Name( string id )
		{
			var last = id[(id.LastIndexOf( '.' ) + 1)..].Replace( '_', ' ' ).Replace( '-', ' ' );
			return last.Length == 0 ? id : char.ToUpperInvariant( last[0] ) + last[1..];
		}
		return "For " + string.Join( ", ", jobs.Where( x => !string.IsNullOrEmpty( x ) ).Take( 3 ).Select( Name ) ) + (jobs.Count > 3 ? "…" : "");
	}

	/// <summary>Short English line for a refusal or stop reason.</summary>
	internal static string Reason( DrnProcessRefusal code ) => code switch
	{
		DrnProcessRefusal.Disabled => "Processing is off on this server.",
		DrnProcessRefusal.UnknownRecipe => "This recipe isn't available on this server.",
		DrnProcessRefusal.WrongStation => "Stand closer to the station to use it.",
		DrnProcessRefusal.WrongJob => "This recipe is for another job.",
		DrnProcessRefusal.MissingInputs => "You don't have everything this recipe needs.",
		DrnProcessRefusal.Busy => "You're already making something. Wait a moment.",
		DrnProcessRefusal.NotRunning => "Nothing is running.",
		DrnProcessRefusal.Interrupted => "Stopped: you left the station. Your items are back.",
		DrnProcessRefusal.Cancelled => "Cancelled. Your items are back.",
		DrnProcessRefusal.Recovered => "An unfinished recipe was stopped. Your items are back.",
		_ => "Processing is unavailable right now.",
	};

	/// <summary>Apply one ProcessUpdate from the host (also used by the dev session's stand-in replies).</summary>
	internal static void Apply( Guid request, DrnProcessStage stage, DrnProcessRefusal code, string recipeId, string output, int units,
		float seconds )
	{
		var ours = request != Guid.Empty && request == pending;
		switch ( stage )
		{
			case DrnProcessStage.Refused:
				// Only our own waiting request; an old refusal never overwrites newer news.
				if ( !ours ) return;
				pending = Guid.Empty;
				Say( Reason( code ), code == DrnProcessRefusal.NotRunning ? DrnBadge.Tone.Neutral : DrnBadge.Tone.Danger );
				if ( code == DrnProcessRefusal.NotRunning ) Running = "";
				break;
			case DrnProcessStage.Started:
				if ( ours ) pending = Guid.Empty;
				Run( recipeId, output, units, seconds );
				DrnInventoryBrowser.Reload();
				Say( "", DrnBadge.Tone.Neutral );
				break;
			case DrnProcessStage.Finished:
				if ( ours || pendingCancel ) pending = Guid.Empty;
				Running = "";
				Say( $"Made {(units > 1 ? $"{units} × " : "")}{DrnItemPresentation.Name( output )}.", DrnBadge.Tone.Success );
				DrnInventoryBrowser.Reload();
				break;
			case DrnProcessStage.Refunded:
				if ( ours || pendingCancel ) pending = Guid.Empty;
				Running = "";
				Say( Reason( code ), code == DrnProcessRefusal.Cancelled ? DrnBadge.Tone.Neutral : DrnBadge.Tone.Warning );
				DrnInventoryBrowser.Reload();
				break;
			default:
				return;
		}
		Generation++;
	}

	private static void Run( string recipeId, string output, int units, float secondsLeft )
	{
		Running = recipeId ?? "";
		RunningOutput = output ?? "";
		RunningUnits = units;
		var now = RealTime.NowDouble;
		var total = Recipe( Running )?.Seconds ?? secondsLeft;
		runningEnd = now + Math.Max( 0, secondsLeft );
		runningStart = runningEnd - Math.Max( secondsLeft, total );
		Generation++;
	}

	private static void Wait( Guid request, bool cancel )
	{
		pending = request;
		pendingCancel = cancel;
		pendingDeadline = RealTime.NowDouble + AnswerSeconds;
		Note = "";
		Generation++;
	}

	private static void Say( string text, DrnBadge.Tone tone )
	{
		Note = text ?? "";
		NoteTone = tone;
		Generation++;
	}

#if !SERVER
	private static bool subscribed;

	internal static void Subscribe()
	{
		if ( subscribed ) return;
		subscribed = true;
		GameManager.ProcessUpdate += Apply;
	}
#else
	internal static void Subscribe() { }
#endif
}
