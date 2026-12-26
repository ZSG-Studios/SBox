using System.Text.Json.Nodes;

/// <summary>Every setting of every built-in part passes the host's check, so a new part can't be forgotten.</summary>
public static class CircuitSettingCatalogTests
{
	public static string Run()
	{
		if ( !Networking.IsHost || Connection.Local is null ) return "requires solo host";
		var check = new CircuitCheck();
		var rig = new CircuitTestRig();
		try
		{
			foreach ( var entry in CircuitCatalog.Builtins() )
				// A fading door has no live settings.
				if ( entry.Id != "control.fading_door" ) Part( check, rig.Spawn( entry.Id ), entry );
		}
		finally
		{
			rig.Dispose();
		}
		return check.Result();
	}

	static void Part( CircuitCheck check, CircuitComponent part, CircuitCatalogEntry entry )
	{
		var draft = CircuitPartSettings.For( new CircuitPlacer( entry.IsGate ) { Entry = entry.Id } );
		var values = JsonNode.Parse( part.Serialize().ToJsonString() ).AsObject();
		var offered = new HashSet<string>();
		// A draft's properties are the sheet's controls. Its Values is the store behind them.
		if ( draft is not null )
			foreach ( var field in JsonNode.Parse( Json.Serialize( draft ) ).AsObject() )
				if ( field.Key != "Values" ) offered.Add( field.Key );
		// The magnet's Multiple changes its ports, so only a new one can take it.
		if ( part is CircuitMagnet ) offered.Remove( "Multiple" );
		// The Player Filter lists its players in controls of its own.
		if ( part is CircuitPlayerFilterGate ) offered.Add( "Players" );

		// The setting inputs and typed values a part declares must have a control too.
		foreach ( var port in part.Ports.Inputs )
		{
			var name = port.Id == "Mass" && part is CircuitWeight ? "BaseMass" : port.Id == "Color" && part is (CircuitPropControl or CircuitScreen) ? "Colour" : port.Id;
			if ( CircuitTypedInput.Owns( part, port.Id + "Value" ) ) name = port.Id + "Value";
			else if ( !port.IsSetting || part is CircuitPlayerFilterGate || (part is CircuitMagnet && name == "Multiple") ) continue;
			check.True( offered.Contains( name ), entry.Id + " offers " + name );
			offered.Add( name );
		}

		offered.Add( "TagColor" );
		foreach ( var name in offered )
		{
			var patch = new JsonObject();
			patch[name] = values[name]?.DeepClone();
			check.True( CircuitWireSettings.Accepts( part, patch.ToJsonString() ), entry.Id + " accepts " + name );
		}

		if ( part is CircuitForcePart old ) Rules( check, old, entry.Id );
	}

	// A part from before the new rules must show the switch to them, off, and pass it on.
	static void Rules( CircuitCheck check, CircuitForcePart part, string id )
	{
		part.NewPush = false;
		var live = CircuitCatalogSheet.LiveDraft( part );
		var draft = live is null ? null : CircuitPartSettings.For( live ) as CircuitForceDraft;
		check.True( draft is not null, id + " offers the switch to the new rules" );
		if ( draft is null ) return;
		check.True( !draft.NewPush, id + " shows it off on an old part" );
		draft.NewPush = true;
		var patch = new JsonObject();
		patch["NewPush"] = JsonNode.Parse( live.Settings ).AsObject()["NewPush"]?.DeepClone();
		check.True( draft.NewPush && CircuitWireSettings.Accepts( part, patch.ToJsonString() ), id + " can be switched over" );
	}
}
