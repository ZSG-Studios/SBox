public sealed partial class GameManager
{
	partial void FindTipTarget( Connection owner, int range, ref Connection target )
	{
		target = NearbyPlayerTarget( owner, range );
	}
}
