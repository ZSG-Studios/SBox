using System.Text;
using DarkRPNext;

sealed class TestJournal : ProfileJournal
{
	internal readonly Dictionary<string, string> Data = new();
	internal bool Corrupt { get; set; }
	internal Func<IEnumerable<string>> PropertyRoster { get; set; }
	protected override IEnumerable<string> PropertyAccountDirectories() => PropertyRoster?.Invoke();
	internal Action<string, string> WriteOverride { get; set; }
	protected override IEnumerable<string> Files( string directory ) => Data.Keys
		.Where( path => path.StartsWith( directory + "/" ) && path.EndsWith( ".json" ) )
		.Select( path => path[(directory.Length + 1)..] );
	internal int Reads { get; private set; }
	internal string FailReadAt { get; set; }
	protected override string Read( string path )
	{
		Reads++;
		if ( path == FailReadAt ) throw new System.IO.IOException( path );
		return Corrupt ? "null" : Data[path];
	}
	protected override void Create( string path, byte[] contents )
	{
		var json = Encoding.UTF8.GetString( contents );
		if ( WriteOverride is null ) Data.Add( path, json );
		else WriteOverride( path, json );
	}
}
