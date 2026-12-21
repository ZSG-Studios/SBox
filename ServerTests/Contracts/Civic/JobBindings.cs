public sealed partial class GameManager
{
    // This fixture has no enforced-uniform policy or business duty sessions.
    internal int? RequiredUniform( Connection owner ) => null;

    private bool OnDutyAsJob( long account, string jobId ) => false;

    // Client job banners and engine weapon loadouts are outside this server fixture.
    internal void JobNoticeLeft( Connection owner, string previousJobId, string reason ) { }

    private void RefreshJobLoadout( long account ) { }
}
