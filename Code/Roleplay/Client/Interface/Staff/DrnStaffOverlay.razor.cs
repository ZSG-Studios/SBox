using System;
using System.Text.Json;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Mounts and feeds the staff overlay. Only the host's replies turn it on: a granted staff camera
/// (<see cref="DrnStaffCamera"/>) or diagnostics samples, which the host sends only to staff holding
/// <c>drn.diagnostics</c> and stops the moment that access ends.
/// </summary>
public partial class DrnStaffOverlay
{
	private static DrnStaffOverlay instance;
	private static bool hooked;
	private static DrnStaffDiagnostics sample;
	private float fps;

	/// <summary>Latest diagnostics sample, null while diagnostics are off.</summary>
	internal static DrnStaffDiagnostics Sample => sample;
	/// <summary>True while the host streams diagnostics to you.</summary>
	internal static bool DiagnosticsOn => sample is not null;

	private float LocalFps => fps;

	internal static void Hook()
	{
		if ( hooked ) return;
		hooked = true;
#if !SERVER
		DrnStaffAdmin.DiagnosticsReceived += json =>
		{
			if ( json is null ) { sample = null; return; }
			try { sample = JsonSerializer.Deserialize<DrnStaffDiagnostics>( json ); }
			catch ( Exception ) { sample = null; }
			if ( sample is not null ) Ensure();
		};
#endif
	}

	/// <summary>Stop showing diagnostics locally (access lost).</summary>
	internal static void Stop() => sample = null;

	/// <summary>Mount the overlay once in the active scene (never networked, never saved).</summary>
	internal static void Ensure()
	{
		var scene = Game.ActiveScene;
		if ( scene is null || !scene.IsValid() || (instance.IsValid() && instance.Scene == scene) ) return;
		var go = new GameObject( true, "DarkRP Next staff overlay" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
		var screen = go.AddComponent<ScreenPanel>();
		screen.ZIndex = 50;
		instance = go.AddComponent<DrnStaffOverlay>();
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		Panel.StyleSheet.Load( "/Roleplay/Client/Interface/Staff/DrnStaffOverlay.razor.scss" );
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
#if !SERVER
		DrnStaffAdminDev.Pump();
#endif
		if ( Time.Delta > 0 ) fps = fps <= 0 ? 1f / Time.Delta : fps * 0.95f + 0.05f / Time.Delta;
		if ( DrnStaffCamera.Mode == DrnStaffView.None && sample is null ) GameObject.Destroy();
	}

	protected override void OnDestroy()
	{
		if ( instance == this ) instance = null;
		base.OnDestroy();
	}
}
