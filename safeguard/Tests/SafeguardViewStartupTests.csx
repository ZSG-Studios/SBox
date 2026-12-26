/// <summary>Run a moment after the scene starts, on the host and on a guest: each has made its local view.</summary>
public static class SafeguardViewStartupTests
{
	public static string Run()
	{
		var check = new SafeguardCheck();
		var scene = Game.ActiveScene;
		check.Equal( 1, scene.GetAllComponents<SafeguardGhostView>().Count( x => x.IsValid() ), "the local view exists" );
		check.True( SafeguardGhostView.For( scene ).IsValid() && scene.GetAllComponents<SafeguardGhostView>().Count() == 1,
			"asking again makes no second one" );
		return check.Result();
	}
}
