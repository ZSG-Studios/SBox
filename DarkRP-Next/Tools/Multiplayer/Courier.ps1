# A courier parcel taken and handed over the way a player does it: join City Couriers, go on duty, ask the dispatcher,
# walk to the named recipient, hand over (Modules/Services). Dot-sourced by 62-courier and 92-crash.
function Start-Courier {
    $null = Ask A "GameManager.RoleplayCommand('courier')"
    Start-Sleep 3
    # The duty site is at the dispatcher.
    $null = Ask A "stand(find(DrnServicePost).where('Kind', 'Dispatcher').first)"
    $null = Ask A "GameManager.RequestBusinessJoin('drn.courier', new)"   # refused as already employed the second time
    Start-Sleep 3
    $null = Send-Console A 'rp_business_duty drn.courier on'
    Start-Sleep 5
}
function Get-ParcelCount { Ask Server 'GameManager.parcels.count' }
# Takes a parcel at the dispatcher and returns the recipient's post id, or '' when none was given.
function Start-Parcel {
    $null = Ask A "stand(find(DrnServicePost).where('Kind', 'Dispatcher').first)"
    Start-Sleep 1
    $null = Ask A "GameManager.RequestCourierTake('drn.courier', new)"
    Start-Sleep 3
    if ((Get-ParcelCount) -ne '1') { return '' }
    Ask Server 'GameManager.parcels.Values.first.Recipient.Id'
}
# Hands over beside the recipient and returns the host's reply to that player ("... ~ CourierDeliver ~ None ~ $n").
function Send-Parcel([string]$recipient, [string]$who = 'A') {
    $null = Ask $who "stand(find(DrnServicePost).where('PostId', '$recipient').first)"
    Start-Sleep 10   # the host refuses a delivery sooner than the walk could take
    $null = Ask $who 'watch(GameManager.ServiceResultReply)'
    $null = Ask $who 'GameManager.RequestCourierHandOver(new)'
    Start-Sleep 3
    Ask $who 'seen(GameManager.ServiceResultReply)'
}
