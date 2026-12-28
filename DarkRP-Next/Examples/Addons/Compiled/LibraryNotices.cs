namespace CityExamples
{
	using System.Collections.Generic;
	using DarkRPNext;

	/// <summary>Compile with the game. Contribute once per fresh candidate.</summary>
	public static class LibraryNotices
	{
		public static void Register( ICollection<NoticeboardDefinition> registrations )
		{
			registrations.Add( new NoticeboardDefinition(
				1, "library.returns", "Read return instructions", "After-hours returns",
				"Leave books in the brass slot by the side entrance. Please bring maps back to the desk." ) );
		}
	}
}
