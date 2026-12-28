namespace DarkRPNext;

internal sealed record PaymentReview( object SenderAdmission, object RecipientAdmission, double Started );

internal sealed record PaymentQuote( Guid Code, Guid Receipt, Guid Sender, Guid Recipient,
	Profile From, Profile To, int Amount, double IssuedAt, RpSettings Settings, PaymentReview Review = null, int Fee = 0 );

internal sealed class PaymentQuotes
{
	internal const int Lifetime = 30;
	private readonly Dictionary<Guid, PaymentQuote> pending = new();

	internal static bool Enabled( RpSettings settings ) =>
		settings is not null && settings.Enabled( "Characters" ) && settings.Enabled( "Economy" );

	internal static bool Parse( string target, string amount, out long account, out int value )
	{
		account = 0;
		value = 0;
		static bool Digits( string text, int max ) => !string.IsNullOrEmpty( text ) && text.Length <= max
			&& text[0] != '0' && text.All( c => c is >= '0' and <= '9' );
		return Digits( target, 19 ) && Digits( amount, 10 )
			&& long.TryParse( target, out account ) && int.TryParse( amount, out value );
	}

	internal void Cancel( Guid sender ) => pending.Remove( sender );

	internal void Release( Guid session )
	{
		Cancel( session );
		foreach ( var quote in pending.Values.Where( q => q.Recipient == session ).ToArray() )
			Cancel( quote.Sender );
	}

	internal PaymentQuote Issue( IProfileReader profiles, Guid sender, Guid recipient, int amount, double now, RpSettings settings, PaymentReview review = null, int fee = 0 )
	{
		foreach ( var quote in pending.Values.Where( q => !Current( q, now ) ).ToArray() )
			Cancel( quote.Sender );
		Cancel( sender );
		var from = profiles.Get( sender );
		var to = profiles.Get( recipient );
		if ( !Enabled( settings ) || from is null || to is null || !double.IsFinite( now ) ) return null;
		var receipt = Guid.NewGuid();
		static AccountPosition Position( Profile p ) => new( p.Account, p.Sequence, p.Balance, p.Receipt );
		if ( fee < 0 || Transfer.Plan( Position( from ), Position( to ), amount, receipt, fee ) is null ) return null;

		var result = new PaymentQuote( Guid.NewGuid(), receipt, sender, recipient, from, to, amount, now, settings, review, fee );
		pending.Add( sender, result );
		return result;
	}

	internal PaymentQuote FindReview( Guid sender, object admission, Guid code )
	{
		if ( admission is null || code == Guid.Empty || !pending.TryGetValue( sender, out var quote )
			|| quote.Code != code || !ReferenceEquals( quote.Review?.SenderAdmission, admission ) ) return null;
		return quote;
	}

	internal static bool Current( PaymentQuote quote, double now ) =>
		now >= quote.IssuedAt && now - quote.IssuedAt < Lifetime;

	// Profile records are immutable. Even reconnecting with identical balances
	// creates new instances, invalidating quotes from either former session.
	internal PaymentQuote Take( IProfileReader profiles, Guid sender, string code, double now, RpSettings settings, object admission = null )
	{
		if ( code?.Length != 32 || !Guid.TryParseExact( code, "N", out var id )
			|| !pending.TryGetValue( sender, out var quote ) || quote.Code != id
			|| (quote.Review is { } review && !ReferenceEquals( review.SenderAdmission, admission )) ) return null;
		Cancel( sender );
		if ( !Current( quote, now ) || !Enabled( settings ) || !ReferenceEquals( settings, quote.Settings )
			|| !ReferenceEquals( profiles.Get( sender ), quote.From )
			|| !ReferenceEquals( profiles.Get( quote.Recipient ), quote.To ) ) return null;
		return quote;
	}
}
