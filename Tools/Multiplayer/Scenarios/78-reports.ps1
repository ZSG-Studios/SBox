# Rows: U4-31. A reports B; the server accepts it once and refuses the same report again while it is open.
$null = Ask A 'watch(GameManager.ReportDraftResult)'
$null = Ask A "GameManager.SendReportDraft('$($Mp.B)', 'scripted report one', false, new)"
Expect-Soon 'U4-31' 'the report is accepted' { Ask A 'seen(GameManager.ReportDraftResult)' } '~ True' 19
Start-Sleep 5
$null = Ask A "GameManager.SendReportDraft('$($Mp.B)', 'scripted report two', false, new)"
Expect-Soon 'U4-31' 'a second report while one is open is refused' { Ask A 'seen(GameManager.ReportDraftResult)' } '~ False' 19
$null = Ask B 'watch(GameManager.ReportDraftResult)'
$null = Ask B "GameManager.SendReportDraft('$($Mp.B)', 'scripted self report', false, new)"
Expect-Soon 'U4-31' 'a player cannot report themself' { Ask B 'seen(GameManager.ReportDraftResult)' } '~ False' 19
See 'U4-31' 'Report form: reason, review, receipt, tracking, a kept draft and a clarification reply.'
See 'U1-42,U3-17' 'B''s M menu shows no staff pages. (The server refusing B''s log search is checked in logs.)'
