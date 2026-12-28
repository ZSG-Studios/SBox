public sealed partial class GameManager
{
    private readonly List<(Connection Filter, Guid Recipient, Guid Ticket, string Status, string Heading, string Body)> readerCalls = [];
    private void ReceiveReader(Guid recipient, Guid ticket, string status, string heading, string body) =>
        readerCalls.Add((Rpc.Recipient, recipient, ticket, status, heading, body));

    private string CaptureRead(Connection caller, Action action)
    {
        int ordinary = replies.Count, reads = readerCalls.Count;
        action();
        if (Rpc.Recipient != null) throw new Exception("reader filter leaked");
        if (readerCalls.Count == reads)
        {
            if (replies.Count == ordinary) return null;
            if (replies.Count != ordinary + 1 || recipients.Last() != (caller, caller.Id))
                throw new Exception("expected one private fallback");
            var fallback = replies.Last().Split(" | ").Last();
            if (fallback.Contains('\n')) throw new Exception("long response bypassed reader");
            return fallback;
        }
        var call = readerCalls.Last();
        if (readerCalls.Count != reads + 1 || ordinary != replies.Count || call.Filter != caller ||
            call.Recipient != caller.Id || call.Ticket != sessions[caller.Id].Route.Ticket ||
            call.Status != ReplyStatus(caller) || string.IsNullOrEmpty(call.Heading) || string.IsNullOrEmpty(call.Body))
            throw new Exception("expected one private reader response with current status and route");
        return call.Heading + "\n" + call.Body;
    }
}
