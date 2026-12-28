global using System;

[AttributeUsage( AttributeTargets.Method )]
public sealed class ConCmdAttribute : Attribute { public string Help; public ConCmdAttribute( string name ) { } }

namespace DarkRPNext.Api
{
	public static class ReportActions
	{
		public static int Requests;
		public static bool TryRequestOwnReportCounts( Action<int, int> reply, out IDisposable handle ) { Requests++; handle = null; reply( 0, 0 ); return true; }
		public static bool TryRequestOwnReportRoom( bool french, Action<bool, int, int> reply, out IDisposable handle ) { Requests++; handle = null; reply( true, 3, 0 ); return true; }
	}
}

namespace DarkRPNext.Client
{
	public static class DrnDevSession { public static bool Active; }
	public static class Log { public static void Info( string s ) { } }
	public static class RealTime { public static double NowDouble = 100; }
	public struct RealTimeUntil
	{
		private double until;
		public static implicit operator RealTimeUntil( float seconds ) => new() { until = RealTime.NowDouble + seconds };
		public static implicit operator float( RealTimeUntil t ) => (float)(t.until - RealTime.NowDouble);
	}
	public sealed class Connection { public static Connection Local = new(); }
	public static class DrnPage { public enum Status { Loading, Ready, Error } }
	public sealed class DrnServicesState { public static readonly DrnServicesState Empty = new(); }
	public sealed class GameManager
	{
		public static GameManager Current = new();
		public static int Requests;
		public static void RequestServices() => Requests++;
	}
	public class Panel
	{
		public virtual void Tick() { }
		public void StateHasChanged() { }
	}

	public partial class DrnServicesPage : Panel
	{
		private const double LoadSeconds = 6, ReplySeconds = 6;
		private bool started, loaded, failed;
		private double loadSince, pendingSince = 0;
		private Guid pending;
		private string pendingKey;
		private string WrittenOnly => pendingKey;
		private bool Busy => pending != Guid.Empty;
		// A real state once the server has been asked.
		private static DrnServicesState State => GameManager.Requests > 0 ? new() : DrnServicesState.Empty;
		private void Subscribe() { }
		public DrnPage.Status Status => PageState;
		public void Retry() => Reload();
	}

	public sealed class DrnReportsDev
	{
		public (int Waiting, int WithStaff) OwnCounts() => default;
		public (bool Enabled, int Slots, int Wait) OwnRoom() => default;
	}
	public static class DrnReportLink { public static void Pump() { } }
	public static class DrnMenu { public static bool FrenchSelected() => false; }

	public partial class DrnReportsPage : Panel
	{
		private DrnPage.Status state = DrnPage.Status.Loading;
		private string stateTitle, stateDetail, caseRequest, ListenHostDetail = "";
		private int unclaimed, claimed, slots, wait, answers, summaryVersion;
		private string Title => stateTitle;
		private bool enabled, started;
		private RealTimeUntil deadline;
		private ReportViewer reportViewer, caseViewer;
		private sealed class ReportViewer { public bool Current => true; }
		private IDisposable countsRequest, roomRequest;
		private static bool ListenHostOnly => false;
		private bool ReportCurrent => reportViewer != null;
		private static ReportViewer Viewer() => new();
		private void RetireReports() { }
		private void CheckStaff() { }
		private void StartMine() { }
		private void TickMine() { }
		private void TickForm() { }
		private void AttachReply() { }
		private void ShowCase( string id ) { }
		private void Cancel() => summaryVersion++;
		private void QueueReport( string key, Action live, Action<DrnReportsDev> dev ) => live();
		public DrnPage.Status Status => state;
		public void Retry() => Read();
	}
}
