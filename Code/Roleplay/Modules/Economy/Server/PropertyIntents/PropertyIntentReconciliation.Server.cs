#nullable enable
namespace DarkRPNext;

/// <summary>A historical acquisition, independent of the current owner and current listing.</summary>
internal readonly record struct PropertyTitleReceipt(
	Guid TransactionId, long Buyer, string MapId, string GroupId, long VacantRevision )
{
	internal bool Valid => PropertyIntent.ValidIdentity( TransactionId, Buyer, MapId, GroupId, VacantRevision );

	internal static PropertyTitleReceipt From( PropertyIntent terms ) =>
		new( terms.TransactionId, terms.Buyer, terms.MapId, terms.GroupId, terms.VacantRevision );
}

// Prospective recovered evidence only. There is no funds ledger or payment authority here.
internal enum PropertyFundsState { Unknown, Held, Settled, Cancelled }
internal readonly record struct PropertyFundsReceipt( PropertyIntent Terms, PropertyFundsState State );

internal enum PropertyEvidenceState { Unavailable, Missing, Found, Conflict }

/// <summary>A single verified lookup. Even an absence belongs to a specific transaction.</summary>
internal readonly struct PropertyEvidence<T> where T : struct
{
	internal Guid TransactionId { get; }
	internal PropertyEvidenceState State { get; }
	internal T Value { get; }

	private PropertyEvidence( Guid id, PropertyEvidenceState state, T value )
	{
		TransactionId = id;
		State = state;
		Value = value;
	}

	internal static PropertyEvidence<T> Missing( Guid id ) => new( id, PropertyEvidenceState.Missing, default );
	internal static PropertyEvidence<T> Found( Guid id, T value ) => new( id, PropertyEvidenceState.Found, value );
	internal static PropertyEvidence<T> Conflict( Guid id ) => new( id, PropertyEvidenceState.Conflict, default );
}

internal enum PropertyPaymentDecision
{
	Unavailable, Conflict, Orphaned, Missing, PendingHold, PendingTitle, PendingSettlement, Settled, Cancelled
}

/// <summary>Classify one consistent recovered snapshot. No decision authorizes a write or grants rights.</summary>
internal static class PropertyIntentReconciliation
{
	internal static PropertyPaymentDecision Decide( Guid transactionId,
		PropertyEvidence<PropertyIntent> intent, PropertyEvidence<PropertyTitleReceipt> title,
		PropertyEvidence<PropertyFundsReceipt> funds, PropertyIntent? originalTerms = null )
	{
		if ( intent.State == PropertyEvidenceState.Unavailable || title.State == PropertyEvidenceState.Unavailable
			|| funds.State == PropertyEvidenceState.Unavailable )
			return PropertyPaymentDecision.Unavailable;

		if ( transactionId == Guid.Empty || intent.TransactionId != transactionId
			|| title.TransactionId != transactionId || funds.TransactionId != transactionId
			|| intent.State == PropertyEvidenceState.Conflict || title.State == PropertyEvidenceState.Conflict
			|| funds.State == PropertyEvidenceState.Conflict )
			return PropertyPaymentDecision.Conflict;

		var hasIntent = intent.State == PropertyEvidenceState.Found;
		var hasTitle = title.State == PropertyEvidenceState.Found;
		var hasFunds = funds.State == PropertyEvidenceState.Found;
		// Recovery can start from an orphaned receipt without inventing an agreed price.
		PropertyIntent? terms = originalTerms;
		if ( hasIntent ) terms ??= intent.Value;
		if ( hasFunds ) terms ??= funds.Value.Terms;
		if ( terms is { } expected )
		{
			if ( !expected.Valid || expected.TransactionId != transactionId
				|| (hasIntent && intent.Value != expected) || (hasFunds && funds.Value.Terms != expected)
				|| (hasTitle && title.Value != PropertyTitleReceipt.From( expected )) )
				return PropertyPaymentDecision.Conflict;
		}
		else if ( hasTitle && (!title.Value.Valid || title.Value.TransactionId != transactionId) )
			return PropertyPaymentDecision.Conflict;

		if ( hasFunds && (funds.Value.State is not (PropertyFundsState.Held or PropertyFundsState.Settled or PropertyFundsState.Cancelled)
			|| (hasTitle && funds.Value.State == PropertyFundsState.Cancelled)) )
			return PropertyPaymentDecision.Conflict;

		if ( !hasIntent )
			return hasTitle || hasFunds ? PropertyPaymentDecision.Orphaned : PropertyPaymentDecision.Missing;
		if ( !hasFunds )
			return hasTitle ? PropertyPaymentDecision.Orphaned : PropertyPaymentDecision.PendingHold;

		return funds.Value.State switch
		{
			PropertyFundsState.Held => hasTitle ? PropertyPaymentDecision.PendingSettlement : PropertyPaymentDecision.PendingTitle,
			PropertyFundsState.Settled => hasTitle ? PropertyPaymentDecision.Settled : PropertyPaymentDecision.Orphaned,
			PropertyFundsState.Cancelled => PropertyPaymentDecision.Cancelled,
			_ => PropertyPaymentDecision.Conflict
		};
	}
}
