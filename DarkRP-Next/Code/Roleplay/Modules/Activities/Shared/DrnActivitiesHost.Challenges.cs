using System.Globalization;
using System.Text.Json;

namespace DarkRPNext;

// Job challenges, the public progress API, the reward queue and the saved state. Challenge progress, event
// registrations and attendance, and unpaid rewards are saved by the dedicated host (drn_activities/state.json, through
// BackendSave) so a restart or a reconnect keeps them; the editor dev session keeps them in memory. Each reward has a fixed receipt, so it is paid at most once even
// if the saved state is lost.
public sealed partial class DrnActivitiesHost
{
	internal sealed class ChallengeState
	{
		public int Progress { get; set; }
		public bool Done { get; set; }
		public bool Paid { get; set; }
	}

	internal sealed class PendingReward
	{
		public Guid Receipt { get; set; }
		public long Account { get; set; }
		public int Amount { get; set; }
		public string Label { get; set; } = "";
		public bool City { get; set; }
		/// <summary>"account|challenge@period" when paying a challenge, so its Paid flag is set.</summary>
		public string Challenge { get; set; }
		internal double NextTry;
		internal bool ToldOverCap;
	}

	internal sealed class SavedState
	{
		public int Version { get; set; } = 1;
		/// <summary>Account (SteamID64 as text) → "challenge@period" → progress.</summary>
		public Dictionary<string, Dictionary<string, ChallengeState>> Challenges { get; set; } = new();
		public List<PendingReward> Pending { get; set; } = new();
		/// <summary>Registrations for events that haven't ended, with attendance so far. Missing in files before them.</summary>
		public List<SavedEventEntry> Events { get; set; } = new();
	}

	internal sealed class SavedEventEntry
	{
		/// <summary>"event id@start Unix seconds".</summary>
		public string Key { get; set; }
		public long Account { get; set; }
		public string Name { get; set; } = "";
		public double Present { get; set; }
		public int Progress { get; set; }
		public bool GoalDone { get; set; }
	}

	private SavedState state = new();
	private bool stateLoaded, stateDirty;
	private double nextSave, nextPayout;
	private const int MaxPending = 2000;

	private static bool ChallengesOn => On && rules.Challenges.Enabled;

	/// <summary>
	/// Host: count progress for a player toward their challenges and the running events, for any metric
	/// (<see cref="DrnActivityMetrics"/>). Other modules call this when something happens: Services for a fare or a
	/// repair, Medical for a treatment, Stores for a sale. Ignored when Activities is off, the player is marked away or
	/// isn't ready. Amount 1 to 1000. Returns true when it was counted.
	/// </summary>
	public static bool Record( Connection owner, string metric, int amount = 1 )
	{
		if ( !Active || Current is not { } host || owner is null || !DrnActivityMetrics.ValidId( metric ) || amount is < 1 or > 1000
			|| !host.visitors.TryGetValue( owner.Id, out var visitor ) || !ReferenceEquals( visitor.Owner, owner ) ) return false;
		return host.RecordFor( visitor, metric, amount );
	}

	/// <summary>Host: <see cref="Record(Connection, string, int)"/> by SteamID64, for observers that only know the account.</summary>
	public static bool Record( long account, string metric, int amount = 1 ) =>
		Current is { } host && host.Find( account ) is { } visitor && Record( visitor.Owner, metric, amount );

	private bool RecordFor( Visitor visitor, string metric, int amount )
	{
		if ( !On || visitor.Away || visitor.Account <= 0 ) return false;
		LoadState();
		if ( ChallengesOn )
		{
			var bonus = ChallengeBonus( visitor );
			var add = (int)Math.Max( amount, (long)amount * bonus / 100 );
			foreach ( var def in rules.Challenges.List ?? [] )
			{
				if ( def.Metric != metric || !DrnActivityMetrics.JobMatches( def.Jobs, visitor.Job ) ) continue;
				var key = $"{def.Id}@{PeriodKey( def.Period, UtcNow )}";
				var account = visitor.Account.ToString( CultureInfo.InvariantCulture );
				if ( !state.Challenges.TryGetValue( account, out var rows ) ) state.Challenges[account] = rows = new();
				if ( !rows.TryGetValue( key, out var row ) ) rows[key] = row = new ChallengeState();
				if ( row.Done ) continue;
				row.Progress = (int)Math.Min( def.Goal, (long)row.Progress + add );
				stateDirty = true;
				visitor.LastSnapshot = null;
				if ( row.Progress < def.Goal ) continue;
				row.Done = true;
				if ( def.Reward > 0 )
				{
					Queue( Receipt( $"challenge/{key}/{visitor.Account}" ), visitor.Account, def.Reward, def.Title, $"{account}|{key}" );
					Notice( visitor.Owner, "task_alt", $"Challenge complete: {def.Title}. {Money( def.Reward )} is on its way to your bank.", 2, 6 );
				}
				else
				{
					row.Paid = true;
					Notice( visitor.Owner, "task_alt", $"Challenge complete: {def.Title}.", 2, 5 );
				}
			}
		}
		EventProgress( visitor, metric, amount );
		return true;
	}

	/// <summary>"d20261218" for a day, "w20261214" (that week's Monday) for a week. UTC.</summary>
	internal static string PeriodKey( string period, DateTime utc ) => period == "weekly"
		? "w" + WeekStart( utc ).ToString( "yyyyMMdd", CultureInfo.InvariantCulture )
		: "d" + utc.ToString( "yyyyMMdd", CultureInfo.InvariantCulture );

	private static DateTime WeekStart( DateTime utc ) => utc.Date.AddDays( -(((int)utc.DayOfWeek + 6) % 7) );

	private static long ResetsAt( string period, DateTime utc ) => new DateTimeOffset(
		period == "weekly" ? WeekStart( utc ).AddDays( 7 ) : utc.Date.AddDays( 1 ), TimeSpan.Zero ).ToUnixTimeSeconds();

	private DrnChallengeView[] BuildChallenges( Visitor visitor )
	{
		LoadState();
		var utc = UtcNow;
		state.Challenges.TryGetValue( visitor.Account.ToString( CultureInfo.InvariantCulture ), out var rows );
		var list = new List<DrnChallengeView>();
		foreach ( var def in rules.Challenges.List ?? [] )
		{
			if ( !DrnActivityMetrics.JobMatches( def.Jobs, visitor.Job ) ) continue;
			ChallengeState row = null;
			rows?.TryGetValue( $"{def.Id}@{PeriodKey( def.Period, utc )}", out row );
			list.Add( new DrnChallengeView
			{
				Id = def.Id, Title = def.Title, Period = def.Period, Metric = def.Metric, Goal = def.Goal,
				Progress = Math.Min( row?.Progress ?? 0, def.Goal ), Reward = def.Reward, Done = row?.Done == true,
				Paid = row?.Paid == true, ResetsAt = ResetsAt( def.Period, utc )
			} );
		}
		return list.ToArray();
	}

	// ---- Reward queue ----

	private void Queue( Guid receipt, long account, int amount, string label, string challenge )
	{
		if ( amount <= 0 || account <= 0 || state.Pending.Any( p => p.Receipt == receipt ) ) return;
		if ( state.Pending.Count >= MaxPending )
		{
			Log.Warning( $"[drn.activities] reward queue full; {Money( amount )} for {account} ({label}) dropped" );
			return;
		}
		state.Pending.Add( new PendingReward { Receipt = receipt, Account = account, Amount = amount, Label = label ?? "", City = rules.CityPays, Challenge = challenge } );
		stateDirty = true;
		nextPayout = 0;
	}

	private void PayoutTick( double now )
	{
		LoadState();
		if ( stateDirty && now >= nextSave ) Save( now );
		if ( now < nextPayout || state.Pending.Count == 0 ) return;
		nextPayout = now + 2;
		foreach ( var pending in state.Pending.ToArray() )
		{
			if ( now < pending.NextTry ) continue;
			var visitor = Find( pending.Account );
			if ( visitor is null || !Ready( visitor.Owner ) ) continue;
			var result = DrnRewardResult.Unavailable;
			try { BackendPay( visitor.Owner, pending.Account, pending.Amount, pending.Receipt, pending.City, ref result ); }
			catch ( Exception e )
			{
				// The entry may have committed: retry with the same receipt, which then answers Repeated.
				Log.Warning( $"[drn.activities] reward {pending.Receipt} for {pending.Account} threw: {e.Message}" );
				result = DrnRewardResult.Unavailable;
			}
			switch ( result )
			{
				case DrnRewardResult.Paid:
					state.Pending.Remove( pending );
					MarkPaid( pending );
					Notice( visitor.Owner, "account_balance", $"{Money( pending.Amount )} to bank · {pending.Label}", 2, 5 );
					stateDirty = true;
					break;
				case DrnRewardResult.Refused:
					state.Pending.Remove( pending );
					Log.Warning( $"[drn.activities] reward {pending.Receipt} ({Money( pending.Amount )} for {pending.Account}, {pending.Label}) refused by the ledger" );
					Notice( visitor.Owner, "block", pending.City ? $"The city treasury couldn't pay your reward ({pending.Label})." : $"Your reward couldn't be paid ({pending.Label}).", 1, 6 );
					stateDirty = true;
					break;
				case DrnRewardResult.OverCap:
					// The city's rewards cap resets at 00:00 UTC; the reward stays queued (and saved) until then.
					var untilReset = ResetsAt( "daily", UtcNow ) - Unix;
					pending.NextTry = now + Math.Clamp( untilReset + 5, 15, 86400 );
					if ( !pending.ToldOverCap )
					{
						pending.ToldOverCap = true;
						Notice( visitor.Owner, "schedule", $"The city's reward budget for today is used up. Your {Money( pending.Amount )} ({pending.Label}) is paid after midnight UTC.", 1, 7 );
					}
					break;
				default:
					pending.NextTry = now + 15;
					break;
			}
		}
	}

	private void MarkPaid( PendingReward pending )
	{
		if ( pending.Challenge?.Split( '|' ) is not [var account, var key] ) return;
		if ( state.Challenges.TryGetValue( account, out var rows ) && rows.TryGetValue( key, out var row ) ) row.Paid = true;
		if ( Find( pending.Account ) is { } visitor ) visitor.LastSnapshot = null;
	}

	// ---- Saved state ----

	private static readonly JsonSerializerOptions stateJson = new() { WriteIndented = false, MaxDepth = 8 };

	private void LoadState()
	{
		if ( stateLoaded ) return;
		stateLoaded = true;
		string json = null;
		BackendLoad( ref json );
		if ( string.IsNullOrEmpty( json ) ) return;
		try
		{
			var loaded = JsonSerializer.Deserialize<SavedState>( json, stateJson );
			if ( loaded?.Challenges is null || loaded.Pending is null ) throw new JsonException( "Missing sections." );
			state = loaded;
			state.Pending.RemoveAll( p => p is null || p.Receipt == Guid.Empty || p.Account <= 0 || p.Amount <= 0 );
			state.Events ??= new();
			state.Events.RemoveAll( e => e is null || string.IsNullOrEmpty( e.Key ) || e.Account <= 0 );
			// A completed challenge whose reward was not saved as pending is queued again; its receipt makes that safe.
			foreach ( var (account, rows) in state.Challenges )
				foreach ( var (key, row) in rows )
				{
					if ( !row.Done || row.Paid || !long.TryParse( account, NumberStyles.None, CultureInfo.InvariantCulture, out var id ) ) continue;
					var def = rules.Challenges.List?.FirstOrDefault( c => key.StartsWith( c.Id + "@", StringComparison.Ordinal ) );
					if ( def is { Reward: > 0 } ) Queue( Receipt( $"challenge/{key}/{id}" ), id, def.Reward, def.Title, $"{account}|{key}" );
				}
		}
		catch ( Exception e )
		{
			// Never overwrite a file we could not read: keep it aside by not saving until something changes.
			Log.Warning( $"[drn.activities] saved state unreadable, starting empty: {e.Message}" );
			state = new SavedState();
		}
	}

	private void Save( double now )
	{
		nextSave = now + 30;
		stateDirty = false;
		// Keep only this day's and this week's progress.
		var utc = UtcNow;
		var keep = new HashSet<string>( StringComparer.Ordinal ) { PeriodKey( "daily", utc ), PeriodKey( "weekly", utc ) };
		foreach ( var account in state.Challenges.Keys.ToArray() )
		{
			var rows = state.Challenges[account];
			foreach ( var key in rows.Keys.ToArray() )
			{
				var period = key[(key.LastIndexOf( '@' ) + 1)..];
				if ( !keep.Contains( period ) && rows[key].Paid || !keep.Contains( period ) && !rows[key].Done ) rows.Remove( key );
			}
			if ( rows.Count == 0 ) state.Challenges.Remove( account );
		}
		state.Events = SavedEvents( Unix );
		BackendSave( JsonSerializer.Serialize( state, stateJson ) );
	}

	private void SaveNow()
	{
		if ( stateLoaded && stateDirty ) Save( RealTime.NowDouble );
	}
}
