using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>The "Prop safety" tab: the host's live Safeguard rules.</summary>
public partial class DrnStaffAdminPage
{
	private DrnStaffSafeguard safeguard;

	private IEnumerable<(DrnSafeguardRule Rule, int Value)> RulesIn( string @group ) =>
		from rule in DrnSafeguardCatalog.Rules
		where rule.Group == @group
		from row in safeguard.Rows
		where row.Key == rule.Key
		select (rule, row.Value);

	private static string RuleHint( DrnSafeguardRule rule )
	{
		if ( rule.IsSwitch || rule.Choice is not null ) return rule.Hint.Length > 0 ? rule.Hint : null;
		var range = $"{DrnFormat.Number( rule.Min )}–{DrnFormat.Number( rule.Max )}";
		return rule.Hint.Length > 0 ? $"{rule.Hint} {range}" : range;
	}

	private string RuleDraft( string key, int value ) => drafts.TryGetValue( "safeguard." + key, out var d ) ? d : value.ToString();

	private bool RuleChanged( string key, int value ) =>
		drafts.TryGetValue( "safeguard." + key, out var d ) && int.TryParse( d, out var v ) && v != value;

	private void SaveRule( DrnSafeguardRule rule, int value )
	{
		if ( !int.TryParse( RuleDraft( rule.Key, value ), out var v ) ) { notice = "Enter a whole number."; return; }
		if ( v < rule.Min || v > rule.Max ) { notice = $"{rule.Label}: use {DrnFormat.Number( rule.Min )}–{DrnFormat.Number( rule.Max )}."; return; }
		SetRule( rule.Key, v );
	}

	private void SetRule( string key, int value ) => Act( DrnStaffOp.SetSafeguard, key, value: value );

	// Turning all protection off, or letting lag delete props, is confirmed first.
	private void SwitchRule( Panel from, DrnSafeguardRule rule, bool on )
	{
		if ( rule.Key == "Enabled" && !on )
			DrnConfirm.Open( from, "Turn off all prop safety?", "Props can then hurt, push and trap players until you turn it back on.",
				"Turn off", () => SetRule( rule.Key, 0 ) );
		else SetRule( rule.Key, on ? 1 : 0 );
	}

	private void ChooseRule( Panel from, DrnSafeguardRule rule, int value )
	{
		if ( rule.Key == "LagAction" && value == 1 )
			DrnConfirm.Open( from, "Remove props when the server lags?", "Moving props nobody is holding are deleted. This can't be undone for them.",
				"Remove them", () => SetRule( rule.Key, 1 ) );
		else SetRule( rule.Key, value );
	}
}
