# Private report menu

Include [ReportQueue.Client.cs](ReportQueue.Client.cs) in a compiled client menu referencing the game API. Give it a private panel with room to scroll. Keep one handle per visit.

```csharp
private CityExamples.ReportQueue queue;

void OpenQueue( Sandbox.UI.Panel parent )
{
    if ( CityExamples.ReportQueue.TryAttach( parent, out var opened ) )
        queue = opened;
}

void CloseQueue()
{
    queue?.Detach();
    queue = null;
}
```

Call `CloseQueue()` before hiding or replacing the menu and on unload. Reopening on the same parent while attached returns false. A session change retires the controls. Replies use the game's private channel.

- **Review my claims for release** shows the number of active claims in your review. Choose **Keep my claims** to retire the preview or **Confirm reviewed release** to release only claims that still match. Reports stay open. Claims acquired or replaced since the review are excluded. Check F6 for the actual count released.
- Choose **All resolutions** (including uncategorized closures), **Handled**, **Duplicate** or **No action**. Changing filters resets the local history page to one. Choose a page, then click **Read resolution history (F6)** for a private read. This leaves both ID drafts intact.
- **Review help claims for release** counts your claims that still need help and have no answer. Choose **Keep my claims** to cancel the preview or **Release only these help claims** to confirm. The host checks the reviewed claims again and skips any that no longer qualify.
- **Review invitations to dismiss** counts pending invitations in your inbox. Choose **Keep invitations** or **Confirm dismissal**. Dismissal removes only the reviewed invitations that still match.
- **Review outgoing requests to cancel** counts reports with pending requests you sent. Choose **Keep outgoing requests** or **Confirm cancellation**. Cancellation leaves your claims and newly issued requests intact.

Keep retires only the matching preview. After confirmation, check F6 for the actual result. Review again after ten seconds, a staff reload or a change of visit or language.

- **Check my staff access** asks privately which actions the host currently allows. It leaves both typed IDs and page selections intact. Each action still requires a fresh host permission check.
- **Read audit totals (F6)** requests private counts of claims, releases and resolutions across the last 64 recorded actions in this scene. The host checks `drn.audit.read` separately from case access. The totals exclude identities, report IDs and report text. The history expires with the scene. Opening the menu or checking staff access never requests the totals.
- **Open staff composer** opens the existing local form when no competing overlay or text field has focus. A second click leaves the current draft untouched. Enter text only in the form. Opening it neither sends a message nor establishes staff access. **Check message limits** is a separate private request.
- **Still needs help** requests up to three open report IDs in F6, oldest first, including claimed reports. Staff access and help updates must be enabled. This directory has its own page controls. Click the title to read the chosen page. The read leaves claims and the typed case ID untouched.
- **My claims still needing help (F6)** reads one live case held by your staff session per page when the host allows it. Choose a page, then click the title. To revisit that case, enter its full ID in the staff field and choose **Review by ID**. The page read sends no guidance and selects no case.
- **My open report totals (F6)** in the personal section counts reports you submitted. Each open report counts once as waiting, claimed or awaiting your clarification. Use **Check my progress** with your own receipt for an individual update.
- **My report submission limits (F6)** asks for your remaining personal slots and any submission cooldown. The host may report that submissions are disabled. Checking reserves no slot and leaves your draft intact.
- Under **My own report**, enter another player’s exact 17-digit SteamID64, including for an offline player. Alternatively, leave the field empty and click **Choose online player**. Picking a name fills only this field. If the selected connection changes, choose again.
- Click **Check my open reports for this player** to read your open count and, when available, the latest matching receipt in F6. The personal receipt and staff case fields stay unchanged. Enter a receipt separately to check its progress.
- **List unclaimed IDs** requests up to three private references in F6, oldest first. Paste a full 32-digit hexadecimal reference into **Report ID** and click **Review by ID** separately. The list never fills the field or selects a case. A reference can become unavailable between clicks.
- **Read report trail** uses that same **Report ID** to request up to four retained staff actions, newest first. It requires staff history access. Editing the ID resets only the trail to page one, even if you type the previous ID again. Previous and Next change the local page without requesting anything. Click the read button for a fresh private reply. An empty page does not establish that the case never had activity.
- **Review oldest unclaimed still needing help (F6)** requests one private staff review. The host skips claimed reports and those whose authors no longer need help. The read leaves the typed case ID and claims unchanged. A later **oldest claim** uses the ordinary queue and may select a different report.
- Enter the exact **Report ID** and choose **Check second opinion availability** for a private staff reply. The check dismisses any pending confirmation and leaves your drafts intact. It contacts no other reviewer and reserves no access. Availability can change before you confirm.
- For a second opinion, use **Review by ID** and verify in F6 that the exact case is yours. Choose **Review second opinion request**, check the ID and confirm with **Request second opinion**. The host checks the active claim, staff permissions and message limits. Other eligible reviewers receive a fixed request containing the ID only. Draft text stays local. The action neither renews nor transfers the claim. Silence does not confirm delivery.
- To renew your own active timed claim, check the exact **Report ID**, choose **Review claim renewal**, then confirm once and check F6. Renewal requires host approval and starts the original duration again from now. It adds no leftover time. An expired claim cannot be revived. Cancel keeps your drafts.
- If you still claim the report, enter its exact **Report ID** and choose **Review cancellation of my second opinion requests**. Verify the ID, then select **Confirm request cancellation** to withdraw your outstanding requests for that case. **Keep requests** leaves the requests alone. Check F6 for the host decision. You keep the claim. Reviewers can still have copies of messages already delivered.
- **Oldest unclaimed** reads one case directly. **My claimed report** has its own page controls. Previous and Next only change the page number for their section. The host checks permissions on every read.
- **My second review inbox** lists outstanding requests you received this session. Use its own **Previous** and **Next** controls, then click **My second review inbox** to request that page privately. Reading the list leaves the original claim with its reviewer and keeps your typed ID intact. A request can disappear when the original claim ends.
- To dismiss one request, copy its exact ID into **Report ID**, choose **Review inbox dismissal** and check the ID. **Cancel** keeps your draft. **Dismiss from my inbox** asks the host to remove that request only for you. Check F6 for the result. The report stays open and the original claim stays in place.
- **My own report** has its own page controls. If you lost a receipt, click **Find my open receipts** to request up to three IDs from your own open reports, subject to host policy. To check progress, paste one full nonzero 32-character hexadecimal ID without spaces or dashes into **My receipt** and click **Check my progress**. A format warning stays local. An unavailable result does not tell you whether a case was resolved.

- **My resolved reports** has its own page controls. Click **Find my retained receipts** for up to three of your retained resolution references, newest first. The host checks personal report access. The shared history holds up to 64 actions, so a missing receipt does not establish whether a report is still open. The host may have fewer than 22 pages. This read never opens staff history or fills either field.

**Latest open receipt** requests your most recently submitted report that is still open, regardless of page. It uses the current language and the same host policy as the personal list. Changing the language or navigating one list preserves the other page numbers and both typed IDs. Receipt recovery leaves both fields untouched. It never opens staff review or selects a result.

### Staff queue alerts

Choose **Check queue alerts** for a private F6 status reply in the current language. The host reports the delivery language for active alerts and can retire stale enrollment after a settings change. Reading never subscribes you. Your report ID, personal receipt, clarification draft and oldest-claim retry reference stay intact. As with other reads, review any pending confirmation again before submitting.

Under **Staff review**, choose **Enable staff queue alerts** or **Disable staff queue alerts**. Check F6 for the host decision. The buttons display no assumed state. Changing this preference dismisses a pending confirmation and keeps the typed IDs. It leaves personal closure alerts alone.

The host can send a private hint for new unclaimed work. Use **List unclaimed IDs** separately. Opening or closing this menu sends no preference change, review or claim. Detach the panel when leaving to retire old buttons.

### Private closure alerts

Under **My own report**, choose **Enable closure alerts for this session** to request a private notice when one of your reports closes. Choose **Disable closure alerts** to stop them. Both buttons stay available so you can opt out even if personal report access changes. Check the private reply in F6 for the host’s decision. Neither button displays an assumed subscription state.

Alerts start off on each new connection. Opening the menu, changing language, paging and reading a receipt send no alert preference. After a language change, use the newly displayed buttons. The host can suppress a reply when requests arrive too quickly. Silence alone tells you nothing about the current setting.

### Request and answer a clarification

**Awaiting reply** lists up to three of your current staff claims where you requested clarification and the reporter has yet to answer. Click it for a private F6 list in report submission order. It sends no reminder. Changing language keeps the typed IDs and each directory’s page. Click the new button to read again.

**My answered claims** has a separate page. Click it to ask for up to three IDs from your current claims with answers. The host checks access and claim ownership. Copy one exact ID from F6 into **Report ID** and choose **Review by ID** to read that case. Browsing never selects a case or sends a reply.

Choose **Enable answer alerts** to request a private hint when a reporter answers a clarification you requested on a case you still claim. Choose **Disable answer alerts** to stop them. Check F6 for the host decision. This session preference is independent of queue and personal closure alerts. Opening the menu or reading the list never subscribes you. Either button dismisses a pending confirmation while keeping your claim, typed IDs, drafts and retry reference intact.

The staff list and the author list below keep separate pages. Changing language keeps each page and all three text drafts, dismisses confirmations and retires the old controls. After changing pages, use the current **Review by ID** button to review the same typed ID again.

Click **My pending clarification requests** to read up to three of your own receipt IDs in the private F6 reply. The host checks personal report access and includes only unanswered requests with a current authorized reviewer. **Previous** and **Next** move only this list’s cursor. Click the list button again to read the chosen page. A request can disappear after an answer or a claim release while the report stays open.

Copy the intended ID into **My receipt** yourself. Reading pages leaves the staff case ID, personal receipt and clarification text untouched. It dismisses any pending confirmation, so review the draft again before sending.

1. **Staff** — Enter the exact ID of a case you already claim. Click **Review by ID** and verify the case in F6. The review click only requests information. Click **Request clarification** separately to ask the host to send its fixed prompt. The host checks access, the current claim and author availability. A request does not prove delivery.
2. **Author** — Put your own open report ID in **My receipt**. **Check my progress** reads the current status. Enter 1–240 plain text characters in **My private clarification** and click **Review my clarification**. Check the literal text and receipt before choosing **Send my clarification**. The host accepts at most one clarification per open report. Wait for the private result in F6.
3. **Cancel** keeps the drafts. Editing either ID or the clarification, navigating or starting another action removes pending confirmation controls. Reopen and review again after a session change.

For your own open receipt, choose **I no longer need help** or **I still need help**. Review the exact receipt and choice, then confirm once and check F6 for the host response. This request leaves the report open and keeps your clarification unsent. You can request the opposite status later while the report remains open.

To withdraw your own report, paste its exact ID into **My receipt** and choose **Review withdrawal of my report**. Verify the displayed receipt. **Cancel** keeps your drafts and sends nothing. **Confirm withdrawal** asks the host to remove the report from the open queue only if it is still yours, open and unclaimed. A staff member may have claimed it since your last read. The request leaves your private clarification unsent.

Check F6 for the host decision. Silence does not confirm withdrawal. Editing either author field, switching language or leaving the menu retires the confirmation.

To recover a receipt, use **Previous** or **Next** under **My withdrawn reports**, then click **Find my withdrawal receipts**. Navigation changes only this list’s page. F6 shows up to three retained withdrawal IDs, newest first. Copy one into **My receipt** and click **Check my progress** for an exact lookup. Neither read withdraws or reopens a report. **My resolved reports** lists staff resolutions separately. Older receipts can leave the shared 64-action history.

### Send guidance on a claimed report

Enter the full **Report ID** and choose **Review by ID**. Verify your current claim in F6. Choose **Review guidance** for Inventory, Garage, Appearance or Jobs. Check the displayed ID and topic before clicking **Send guidance**. To change topics, cancel and review the case again.

Only the final click requests a fixed private hint. Check F6 for the host decision. This action leaves the report open and never opens a menu for the reporter. Editing the ID, changing language or leaving the visit retires the confirmation.

### Take the oldest available report

Choose **Check my workload (F6)** to request your current claim count, available slots or unlimited status, and the lifetime of a new claim. The host includes the nearest timed expiry when applicable. This read neither takes nor renews a case. It leaves your typed IDs and retry reference intact.

Choose **Review next expiring claim** for a separate private review of your soonest expiring timed claim. The host skips untimed and expired claims and breaks ties in report submission order. The sample leaves the typed case ID alone and never renews or closes the claim.

**Oldest unclaimed** only reads. Choose **Review oldest claim** and then **Confirm oldest claim** to ask the host to take the oldest available report when it processes the request. That case may differ from an earlier read. The menu leaves **Report ID** and **My receipt** alone. Check F6 and enter the returned ID yourself to select a case.

For the help queue, choose **Review help-only claim** and **Confirm help-only claim**. The host considers only unclaimed reports whose authors still need help. If help updates are disabled or no such report remains, the request ends there. It never switches to the full queue.

If you missed a reply, retry in the same visit using the matching buttons.

| Original request | Review | Confirm |
| --- | --- | --- |
| Full queue | Review retry of last oldest claim | Confirm retry |
| Help only | Review help-only retry | Confirm help-only retry |

Each queue keeps its own last request ID. A retry reuses that ID, including after an empty result. A fresh confirmation can take another case and replaces only that queue’s retry ID. Switching queues dismisses the old confirmation. Cancel keeps both retry IDs. Closing the menu discards them. Both queues share the host’s session limit.

### Pick up an unclaimed report at shift change

1. Choose **List unclaimed IDs** and copy the exact ID from F6 into **Report ID**. The list is a snapshot. Another staff member may claim the case first.
2. Choose **Review shift claim** and compare all 32 digits with F6. **Cancel** keeps the ID. Editing it, switching pages or changing language requires a fresh review.
3. **Confirm claim** sends one request for that ID. Check the private F6 outcome before continuing. If unavailable, read the list again. The menu never substitutes another case.
4. Once the host confirms your claim, choose **Review acknowledgment**. Verify the same ID and click **Confirm acknowledgment** to mark receipt while keeping the case open. Check F6 for the result.
5. To hand off the case, choose **Review claim release** and verify the ID again. **Confirm release** asks to end your claim while leaving the report open for another reviewer. Check F6 before assuming the case is available.

These actions are independent. Canceling any review keeps the typed ID. A claim may expire between clicks, and the host checks the current assignment on each request. No reply triggers a follow-up action.

### Close a report without a category

Staff with `drn.reports.resolve` can use a known **Report ID** even without case read access. Enter the full nonzero 32-digit hexadecimal ID and choose **Review closure without a category**. This step displays the exact ID locally. It cannot verify the report contents or your permissions.

Check the ID, then choose **Cancel** or **Confirm closure without a category**. Only confirmation calls `ReportActions.TryResolveGeneric(id, french)`. Both closure methods require an exact nonzero 32-digit hexadecimal ID. A true return means local validation passed. Check F6 for the host decision. This path records no category. A failed categorized request never triggers it.

### Close a claimed report with a category

1. Enter the full **Report ID** and click **Review by ID**. Check the private F6 reply to verify the case and your current claim.
2. Choose **Review closure** for **Handled**, **Duplicate** or **No action**. This local step sends nothing. Even **No action** will close the case if you confirm and the host accepts.
3. Check the displayed ID and outcome. Click **Confirm closure** to request that exact result once. Check F6 for the host decision. The host rechecks permissions and your current claim.

To change the outcome, cancel and review the case again. Switching between the two closure paths requires a fresh confirmation. Editing a field, navigating, switching language or replacing the session retires the confirmation. Opening the menu sends nothing.
