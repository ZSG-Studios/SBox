// Double for Code/Roleplay/Client/DrnMenuPlaceholder.razor (Razor components aren't compiled in this suite).
// DrnMenuShell.Shell.cs builds its Spec for rail destinations whose page is not on main yet.
using System.Collections.Generic;
using Sandbox.UI;

namespace DarkRPNext.Client
{
	public sealed class DrnMenuPlaceholder : Panel
	{
		public sealed record Entry( string Label, string Icon, System.Action Run );
		public sealed record Spec( string Title, string Line, string Icon, IReadOnlyList<Entry> Actions );

		public Spec Page { get; set; }
	}
}
