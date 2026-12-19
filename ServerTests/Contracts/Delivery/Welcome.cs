// Engine doubles for the admission path and a hook run after each reply (Checks.cs uses it to model a turnover).
namespace DarkRPNext
{
    internal sealed class MapSettingsStartup
    {
        internal static MapSettingsStartup Get(global::Scene scene) => scene?.MapSettings;
        internal bool ReadyForAdmission() => Ready;
        internal bool Ready = true;
    }
}
static class Global
{
    internal sealed class IConnectionEvents { internal void OnPlayerJoined(Connection player) { } }
}
public sealed partial class Scene
{
    internal readonly MapSettingsStartup MapSettings = new();
    internal void RunEvent<T>(Action<T> notify) where T : new() => notify(new T());
}
public sealed partial class GameManager
{
    private Action welcome;
    private readonly List<Connection> created = [], spawned = [];
    private Connection CreatePlayerInfo(Connection channel) { created.Add(channel); return channel; }
    private void SpawnPlayer(Connection data) => spawned.Add(data);
    private void CheckConnectionAchievement(Connection channel) { }
    private void CheckFriendsOnlineStat() { }
    partial void AfterReply()
    {
        var callback = welcome;
        welcome = null;
        callback?.Invoke();
    }

    // CheckWelcome retired (see PairedCourier.cs): it drove the Codex OnActive welcome path that upstream Sandbox no longer has.
    // The doubles above stay: Checks.cs uses the welcome hook after a reply to model an admission turnover.
}
