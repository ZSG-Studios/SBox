# Rows: U6-40. A real Apply on a dedicated server: B picks a clothing colour, the server accepts it, A sees it, and it can be put back.
# Sends the request the Character page's Apply button sends; the button itself is covered by ServerTests/Pages and the editor shots.
$worn = 'player(B).PlayerData.ClothingPreset'
$before = Ask Server $worn
$pick = if ($before -eq '2') { '3' } else { '2' }
$null = Ask B "me.RequestReviewedAppearance($pick, $before, false, new)"
Expect-Soon 'U6-40' 'the server accepts the picked colour' { Ask Server $worn } "^$pick$" 18
Expect-Soon 'U6-40' 'A sees B in that colour' { Ask A $worn } "^$pick$" 18
Start-Sleep 11   # the server's wait between colour changes
$null = Ask B "me.RequestReviewedAppearance($before, $pick, false, new)"
Expect-Soon 'U6-40' 'B puts the earlier colour back' { Ask Server $worn } "^$before$" 18
See 'U6-40' 'On A, B''s clothes change colour and change back; on B, the Character page preview matches.'
