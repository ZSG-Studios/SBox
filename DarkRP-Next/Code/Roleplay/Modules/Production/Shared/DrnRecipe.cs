namespace DarkRPNext;

/// <summary>
/// One processing recipe (P-11): at a <see cref="DrnProcessingStation"/> of kind <see cref="Station"/>, the listed inputs are
/// taken once and, <see cref="Seconds"/> later, <see cref="OutputQuantity"/> units of <see cref="Output"/> are given.
/// <see cref="Jobs"/> null or empty means anyone may use it. Server owners list recipes in configuration (Settings).
/// </summary>
public sealed record DrnRecipe( string Id, string Station, IReadOnlyList<DrnRecipeItem> Inputs, string Output, int OutputQuantity,
	float Seconds, IReadOnlyList<string> Jobs = null );

/// <summary>One recipe input: <see cref="Quantity"/> units of the item <see cref="Product"/> (pack.product).</summary>
public sealed record DrnRecipeItem( string Product, int Quantity );
