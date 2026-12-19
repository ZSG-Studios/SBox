namespace DarkRPNext
{
	using System;
	using System.Linq;

	/// <summary>First veto. A failed callback also vetoes, without exposing exception text.</summary>
	public readonly record struct RuleDenial( string RuleId, bool Faulted );

	/// <summary>Single-threaded, instance-owned restrictions. No result can grant permission.</summary>
	public sealed class DenyRuleRegistry<TContext> where TContext : struct
	{
		private sealed record Entry( string Id, int Order, Predicate<TContext> Denies );
		private Entry[] _rules = Array.Empty<Entry>();

		/// <summary>Remove all rules from subsequent evaluations when their scene ends.</summary>
		internal void Clear() => _rules = Array.Empty<Entry>();

		/// <summary>Register a unique pack.rule ID. Dispose the returned handle to revoke that registration.</summary>
		public bool TryRegister( string id, int order, Predicate<TContext> denies, out IDisposable registration )
		{
			registration = null;
			if ( denies is null || !AddonMetadata.ValidId( id ) ) return false;
			if ( _rules.Any( rule => rule.Id == id ) ) return false;

			var entry = new Entry( id, order, denies );
			_rules = _rules.Append( entry ).OrderBy( rule => rule.Order )
				.ThenBy( rule => rule.Id, StringComparer.Ordinal ).ToArray();
			registration = new Registration( () => _rules = _rules.Where( rule => !ReferenceEquals( rule, entry ) ).ToArray() );
			return true;
		}

		/// <summary>Evaluate a stable snapshot, lowest order then ordinal ID. Null means no additional veto.</summary>
		public RuleDenial? Evaluate( TContext context )
		{
			foreach ( var rule in _rules )
			{
				try
				{
					if ( rule.Denies( context ) ) return new RuleDenial( rule.Id, false );
				}
				catch ( Exception )
				{
					return new RuleDenial( rule.Id, true );
				}
			}
			return null;
		}

		private sealed class Registration : IDisposable
		{
			private Action _revoke;

			public Registration( Action revoke ) => _revoke = revoke;

			public void Dispose()
			{
				_revoke?.Invoke();
				_revoke = null;
			}
		}
	}
}
