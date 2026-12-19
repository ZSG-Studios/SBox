namespace CityExamples
{
	using System.Collections.Generic;
	using DarkRPNext;

	/// <summary>Contribute display metadata once per catalog build. Approval belongs to the host.</summary>
	public static class BinderyProducts
	{
		public static void Register( ICollection<ProductDefinition> products )
		{
			products.Add( new ProductDefinition( 1, "bindery.bookmark", "Linen bookmark",
				"A narrow strip of woven linen with a green tassel." ) );
		}
	}
}
