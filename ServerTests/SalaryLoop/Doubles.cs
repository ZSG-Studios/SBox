public sealed class Scene { }

public enum Stage { FinishUpdate }

public abstract class GameObjectSystem
{
	public static Action Listened;
	public Scene Scene { get; }
	protected GameObjectSystem( Scene scene ) => Scene = scene;
	protected void Listen( Stage stage, int order, Action action, string name ) => Listened = action;
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public Scene Scene = new();
	internal int Ticks;
	private void AdvanceSalaries() => Ticks++;
}
