# Covers: safeguard
<#
.SYNOPSIS
Pictures of Safeguard's Sharing page, with a second player chosen on it, at 720p, 4K, 4:3 and 32:9, each at the
smallest and largest menu scale.

.DESCRIPTION
Needs the Buildkit Play editor open on Steam's s&box, stopped and saved. Hosts privately and joins one guest so
that a player is listed. s&box has no interface scale setting, so the menu's own panel is scaled, 0.75 and 1.5, as
BuildkitBlueprintScreens.ps1 does. The script proves the size and that the menu is whole on screen; look at every
picture. They go to Exports/Joint/sharing-page.
#>
$sheet = "$root\integration\Tests\BuildkitBlueprintScreens.cs.txt"

$shot = @'
var scene = Game.ActiveScene;
var menu = scene.Children.FirstOrDefault( x => x.Name == "workshop_menu" )?.GetComponent<ScreenPanel>().GetPanel().Descendants.FirstOrDefault( x => x.GetType().Name == "ToolsMenu" );
if ( menu is null ) return new { problem = "No menu is open.", box = "" };
var real = AppDomain.CurrentDomain.GetData( "buildkit.workshop.names" ) as HashSet<string>;
if ( real is null ) return new { problem = "Account names are not hidden.", box = "" };
foreach ( var label in menu.Descendants.OfType<Sandbox.UI.Label>() )
	if ( label.IsVisible && label.Text is { } text && real.Any( name => text.Contains( name, StringComparison.OrdinalIgnoreCase ) ) )
		return new { problem = "An account name is on screen.", box = "" };
var rect = menu.Box.Rect;
var outside = rect.Left < -1 || rect.Top < -1 || rect.Right > Screen.Width + 1 || rect.Bottom > Screen.Height + 1;
var bitmap = new Bitmap( __W__, __H__ );
try
{
	scene.Camera.RenderToBitmap( bitmap, true );
	System.IO.File.WriteAllBytes( @"__OUT__", bitmap.ToPng() );
}
finally { bitmap.Dispose(); }
return new { problem = outside ? $"The menu is not whole on screen: {rect} of {Screen.Width}x{Screen.Height}" : "", box = $"{rect.Width:0}x{rect.Height:0}" };
'@

function Test-JointSharingPageGuest {
	try {
			foreach ( $size in @( @( 1280, 720 ), @( 3840, 2160 ), @( 1600, 1200 ), @( 3840, 1080 ) ) ) {
				foreach ( $scale in 0.75, 1.5 ) {
					$w, $h = $size
					$name = "sharing-${w}x$h-$( [int]( $scale * 100 ) )"
					try {
						$all = @{ NAME = ''; W = "$w"; H = "$h"; SCALE = '1'; OUT = '' }
						$all.COMMAND = 'size'; $answer = Invoke-HarnessScript $sheet $all; if ( $answer.problem ) { throw $answer.problem }
						Show-PictureMenu 'safeguard'
						$pick = Invoke-PictureScript 'menu.cs' @{ COMMAND = 'pick-builder'; PAGE = ''; FOLDER = '' }
						if ( $pick.problem ) { throw $pick.problem }
						$all.COMMAND = 'scale'; $all.SCALE = "$scale"; $answer = Invoke-HarnessScript $sheet $all; if ( $answer.problem ) { throw $answer.problem }
						$result = Invoke-Code $script:HostGame $shot @{ W = "$w"; H = "$h"; OUT = "$( $script:PictureFolder.Replace( '\', '/' ) )/$name.png" }
						if ( $result.problem ) { throw $result.problem }
						$script:Taken.Add( $name )
						Say "PASS | $name | menu $( $result.box )"
					}
					catch { Say "FAIL | $name | $_"; $script:Failed.Add( "$name`: $_" ) }
					finally { Hide-PictureMenu }
				}
			}
	}
	finally { Invoke-PictureScript 'view.cs' @{ COMMAND = 'force' } | Out-Null }
}
