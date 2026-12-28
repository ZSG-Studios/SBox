# Rows: U4-30. A job with a required uniform (police) refuses every other colour on the server; off duty the colour can change again.
# Setup: police
$worn = 'player(B).PlayerData.ClothingPreset'
Expect 'U4-30' 'on duty as police B wears the uniform colour' (Wait-Ask Server $worn '^1$' 20) '^1$'
$null = Ask B 'watch(GameManager.ReviewedAppearanceRefusal)'
$null = Ask B 'me.RequestReviewedAppearance(2, 1, false, new)'
Expect-Soon 'U4-30' 'another colour is refused' { Ask B 'seen(GameManager.ReviewedAppearanceRefusal)' } 'UniformRequired' 18
Expect 'U4-30' 'the worn colour does not change' (Ask Server $worn) '^1$'
$null = Send-Console B 'rp_business_duty drn.police off'
Start-Sleep 8
$null = Ask B "me.RequestReviewedAppearance(2, $(Ask Server $worn), false, new)"
Expect-Soon 'U4-30' 'off duty the same colour is accepted' { Ask Server $worn } '^2$' 18
See 'U4-30' 'The Character page shows the colour as locked while on duty and says why.'
