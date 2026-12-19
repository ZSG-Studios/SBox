public sealed partial class GameManager
{
	/// <summary>Request the caller's garage, or park/retrieve one exact instance returned by the host.</summary>
	public static void RequestGarage( string action, string id ) => Current?.RequestPersonalGarage( action, id, Guid.Empty );

	/// <summary>Use a fresh nonempty request ID to match a private GarageReply to this request.</summary>
	public static void RequestGarage( string action, string id, Guid request )
	{
		if ( request == Guid.Empty ) return;
#if !SERVER
		if ( Current?.TryAnswerDevGarage( action, id, request ) == true ) return;
#endif
		Current?.RequestPersonalGarage( action, id, request );
	}

	/// <summary>Identify one active owned vehicle under the host eye trace. Use a fresh private reply ID.</summary>
	public static void FindAimedGarageVehicle( Guid request ) => RequestGarage( "aim", "", request );

	/// <summary>Find a single owned car by its full English or French marker label. Use a fresh private reply ID.</summary>
	public static void FindGarageLabel( string text, Guid request ) => RequestGarage( "find_label", text, request );

	/// <summary>Request one authored title privately. An empty title means no verified name is available.</summary>
	public static void ReadGarageTitle( string id, Guid request, bool french )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageTitle( id, request, french );
	}

	[Rpc.Host]
	private void RequestGarageTitle( string id, Guid request, bool french )
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( HandleGarageTitle( caller, id, request, french ) is { } reply )
			using ( Rpc.FilterInclude( caller ) )
				ReceiveGarageTitle( reply.Recipient, request, reply.Id, reply.Title );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageTitle( Guid recipient, Guid request, string id, string title )
	{
#if !SERVER
		if ( request != Guid.Empty && HasLocalRecipient( recipient ) )
			GarageTitleReply?.Invoke( request, id, title );
#endif
	}

	[Rpc.Host]
	private void RequestPersonalGarage( string action, string id, Guid request )
	{
#if SERVER
		HandleGarage( Rpc.Caller, action, id, request );
#endif
	}

#if !SERVER
	// Each private row is instanceId:modelId:active or instanceId:modelId:parked.
	internal static event Action<string, string> GarageResult;
	internal static event Action<Guid, string, string> GarageReply;
	internal static event Action<Guid, string, string> GarageTitleReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarage( Guid recipient, string status, string rows, Guid request )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		if ( request == Guid.Empty ) GarageResult?.Invoke( status, rows );
		else GarageReply?.Invoke( request, status, rows );
#endif
	}
}
