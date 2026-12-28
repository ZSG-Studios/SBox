public sealed partial class GameManager
{
	public override void Dispose()
	{
		chatPauseHistory.Clear();
		base.Dispose();
	}
}
