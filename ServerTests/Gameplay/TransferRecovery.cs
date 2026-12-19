using DarkRPNext;
using System.Text;

static class TransferRecovery
{
	internal static void Run( Action<bool, string> check )
	{
		var a = new AccountPosition( 1, 0, 500, Guid.Empty );
		var b = new AccountPosition( 2, 0, 200, Guid.Empty );
		var pair = Transfer.Plan( a, b, 125, Guid.NewGuid() );
		var data = new Dictionary<string, string>();
		var mode = "";
		TransferJournal Open() => new( directory => data.Keys.Select( path => path[(directory.Length + 1)..] ),
			path => data[path], ( path, bytes ) =>
			{
				if ( mode == "before" ) throw new IOException();
				var text = Encoding.UTF8.GetString( bytes );
				data.Add( path, mode == "partial" ? text[..^1] : text );
				if ( mode == "lost reply" ) throw new IOException();
			} );

		void Reject( Action operation, string name )
		{
			try { operation(); throw new Exception( name ); }
			catch ( Exception e ) when ( e is IOException or InvalidOperationException ) { check( true, name ); }
		}

		void Validate( TransferHistory history )
		{
			if ( history.For( 1 )?[1].Before != a || history.For( 2 )?[1].Before != b )
				throw new InvalidOperationException( "unexpected starting positions" );
		}

		mode = "before";
		Reject( () => Open().Append( pair, Validate ), "before intent creation" );
		check( !Open().Recover( _ => { } ).Accounts.Any(), "neither posted before intent" );
		Reject( () => Open().Append( pair, _ => throw new InvalidOperationException() ), "failed preflight" );
		check( data.Count == 0, "preflight writes nothing" );

		mode = "partial";
		// a885dbe (D-78 follow-up): the writer no longer reopens the file it wrote, so a write that lands damaged is acknowledged;
		// the host's rolling verifier finds it (JournalRecovery pins that) and a restart refuses it.
		check( Open().Append( pair, Validate ), "a damaged landing is acknowledged without a read-back" );
		Reject( () => Open().Recover( Validate ), "truncated restart" );
		check( data.Count == 1, "retain damaged intent" );
		data.Clear();

		mode = "lost reply";
		Reject( () => Open().Append( pair, Validate ), "interruption after durable intent" );
		mode = "";
		TransferHistory visible = null;
		Reject( () => visible = Open().Recover( history =>
		{
			if ( history.For( 1 )[1].After.Balance != 375 ) throw new Exception( "wrong debit" );
			throw new IOException();
		} ), "interruption checking second account" );
		check( visible is null, "no partial publication" );
		visible = Open().Recover( Validate );
		check( visible.For( 1 )[1] == pair.Debit && visible.For( 2 )[1] == pair.Credit, "both posted on restart" );
		check( !Open().Append( pair, Validate ) && data.Count == 1, "restart retry" );
		var reverse = Transfer.Plan( pair.Credit.After, pair.Debit.After, 25, Guid.NewGuid() );
		check( Open().Append( reverse, Validate ), "second intent" );
		var recovered = Open().Recover( Validate );
		check( recovered.For( 1 )[2].After.Balance == 400 && recovered.For( 2 )[2].After.Balance == 300, "ordered recovery" );

		const string first = "drn_transfers/0.json";
		var original = data[first];
		// Add a field valid elsewhere in the journal, leaving every required value intact.
		foreach ( var (path, extra) in new[] {
			("", "Receipt"), ("Pair", "Index"), ("Pair.Debit", "Balance"), ("Pair.Credit", "Balance"),
			("Pair.Debit.Before", "Delta"), ("Pair.Debit.After", "Delta"),
			("Pair.Credit.Before", "Delta"), ("Pair.Credit.After", "Delta") } )
		{
			var row = System.Text.Json.Nodes.JsonNode.Parse( original );
			var target = row;
			foreach ( var segment in path.Split( '.', StringSplitOptions.RemoveEmptyEntries ) )
				target = target[segment];
			target.AsObject().Add( extra, 1 );
			data[first] = row.ToJsonString();
			Reject( () => Open().Recover( _ => throw new Exception( "published malformed transfer" ) ),
				$"unknown transfer field {path}.{extra}" );
		}
		data[first] = original;
		var restored = Open().Recover( Validate );
		check( restored.Count == 2 && restored.At( 0 ) == pair && restored.At( 1 ) == reverse,
			"exact paired replay after removing unknown fields" );
		data[first] = original.Replace( "\"Delta\":-125", "\"Delta\":-120" );
		Reject( () => Open().Recover( Validate ), "tampered debit" );
		data.Remove( first );
		Reject( () => Open().Recover( Validate ), "intent gap" );
		data[first] = original;
		data["drn_transfers/1.json"] = original.Replace( "\"Index\":0", "\"Index\":1" );
		Reject( () => Open().Recover( Validate ), "duplicate intent on disk" );
	}
}
