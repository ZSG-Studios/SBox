# Staff messages

Grant `drn.staff.message` to each sender and recipient in [moderation roles](Configuration/ModerationRoles.md). Enable the separate [message policy](Configuration/StaffMessages.md). The dedicated host runs `rp_staff_reload` for assignments and `rp_staff_messages_reload` for delivery settings. Initial policy loading happens on the first authorized request. Disabled is the default.

Enter `rp_staff` to compose locally. The host accepts a single plain line, checks the sending account and each recipient at delivery, and includes the sender's account number. Only ready participants with the capability receive the message, including the sender. Sending does not guarantee anyone else is online. The server keeps no message history. While focused, the client keeps up to three updates for 60 seconds. The notification hides the text until you open the composer with `rp_staff`. Closing the composer clears the inbox. Losing focus can discard an update. Previously delivered text cannot be recalled by a role change.

The host retains the last accepted timestamp by account for the longest permitted cooldown. A reconnect cannot reset it within that scene. A reload applies the new interval to previous accepted sends. Initial invalid configuration leaves delivery disabled. An invalid edit preserves the last accepted policy.

For acceptance, use two authorized accounts and an observer. Verify role removal, malformed text, reconnect during cooldown, disabled policy, overlapping forms, session teardown and no contents in chat, console history or logs. Test real generated RPC filters and presentation before release.
