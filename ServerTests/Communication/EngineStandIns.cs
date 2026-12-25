// The engine types Downtown's site registration derives from; the suite has no engine.
public sealed class Scene { }

// DrnChatChannels hands a handler the sender; the suite only passes it through.
namespace Sandbox { public sealed class Connection { } }

public class GameObjectSystem<T>
{
	public GameObjectSystem( Scene scene ) { }
}
