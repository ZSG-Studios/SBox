# Rows: C-04, C-06, P-21. A letter by mailbox and a notice on a bulletin board. Run.ps1 makes letters arrive at once.
$tag = [guid]::NewGuid().ToString('N').Substring(0, 6)
$box = 'find(DrnMailbox).first'
$null = Ask A "stand($box)"
$null = Ask A "DrnComms.OpenMailbox($box.GameObject.Id)"
Start-Sleep 2
$null = Ask A "DrnComms.PostLetter(B, 'subject-1', 'letter-1-$tag', new)"
Start-Sleep 4
$null = Ask B "stand($box)"
$null = Ask B "DrnComms.OpenMailbox($box.GameObject.Id)"
Start-Sleep 2
$null = Ask B 'DrnComms.CollectLetters(new)'
Expect-Soon 'C-04,P-21' 'B collects A''s letter at a mailbox' { Ask B "DrnComms.State.Mail.pick('Body')" } "letter-1-$tag" 19
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus B
$null = Drive B 'tap:m', 'click:text=Messages'
Expect-Soon 'P-21' 'B reads the letter on the Messages page' { @(Drive B "find:type=Label text=letter-1-$tag")[0] } '^[1-9]' 8
Exit-Focus B

$board = 'find(DrnBulletinBoard).first'
$null = Ask A "stand($board)"
$null = Ask A "DrnComms.OpenBoard($board.GameObject.Id)"
Start-Sleep 2
$null = Ask A "DrnComms.PinNotice('notice-1-$tag', 'body-1', new)"
Start-Sleep 4
$null = Ask B "stand($board)"
$null = Ask B "DrnComms.OpenBoard($board.GameObject.Id)"
Expect-Soon 'C-06' 'B reads A''s notice on the board' { Ask B 'DrnComms.Board.Posts.pick(''Title'')' } "notice-1-$tag" 19
Enter-Focus B
$null = Drive B 'tap:m', 'click:text=Messages'
Expect-Soon 'P-21,C-06' 'the board notice is on B''s screen' { @(Drive B "find:type=Label text=notice-1-$tag")[0] } '^[1-9]' 8
Exit-Focus B
See 'C-06' 'Take a notice down, let one expire, and open a map notice with Use.'
