namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;

	/// <summary>Scene-local subscription surface for immutable facts. Use on one thread.</summary>
	public sealed class PostCommitEvents<TEvent> where TEvent : struct
	{
		private Listener[] _listeners = Array.Empty<Listener>();

		private PostCommitEvents() { }

		/// <summary>The committing owner keeps this instance and shares only Events with observers.</summary>
		public sealed class Publisher
		{
			public PostCommitEvents<TEvent> Events { get; } = new();

			/// <summary>Notify synchronously after commit. Returns failed listener IDs in delivery order.</summary>
			public IReadOnlyList<string> Publish( TEvent fact ) => Events.Deliver( fact );

			/// <summary>Release all callbacks, including pending calls in the current delivery, on scene teardown.</summary>
			internal void Clear()
			{
				foreach ( var listener in Events._listeners ) listener.Detach();
				Events._listeners = Array.Empty<Listener>();
			}
		}

		/// <summary>Subscribe once per pack.listener ID. Dispose to skip even pending calls in this delivery.</summary>
		public bool TrySubscribe( string id, int order, Action<TEvent> callback, out IDisposable subscription )
		{
			subscription = null;
			if ( callback is null || !AddonMetadata.ValidId( id ) ) return false;
			if ( _listeners.Any( listener => listener.Id == id ) ) return false;

			var added = new Listener( this, id, order, callback );
			_listeners = _listeners.Append( added ).OrderBy( x => x.Order )
				.ThenBy( x => x.Id, StringComparer.Ordinal ).ToArray();
			subscription = added;
			return true;
		}

		private IReadOnlyList<string> Deliver( TEvent fact )
		{
			List<string> failed = null;
			// Registration replaces the array. Disposing clears the pending callback in this snapshot too.
			foreach ( var listener in _listeners )
			{
				try
				{
					listener.Callback?.Invoke( fact );
				}
				catch ( Exception )
				{
					(failed ??= new List<string>()).Add( listener.Id );
				}
			}
			return failed is null ? Array.Empty<string>() : failed.AsReadOnly();
		}

		private sealed class Listener : IDisposable
		{
			private PostCommitEvents<TEvent> _owner;
			public string Id { get; }
			public int Order { get; }
			public Action<TEvent> Callback { get; private set; }

			public Listener( PostCommitEvents<TEvent> owner, string id, int order, Action<TEvent> callback )
			{
				_owner = owner;
				Id = id;
				Order = order;
				Callback = callback;
			}

			public void Dispose()
			{
				if ( _owner is null ) return;
				_owner._listeners = _owner._listeners.Where( x => x != this ).ToArray();
				Detach();
			}

			internal void Detach()
			{
				Callback = null;
				_owner = null;
			}
		}
	}
}
