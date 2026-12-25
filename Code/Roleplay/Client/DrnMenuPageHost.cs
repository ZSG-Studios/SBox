using System;
using System.Linq;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Mounts one rail destination in the M-menu shell. A page owner's Drn&lt;Name&gt;Page (CLAUDE.md, M-menu page
/// contract) is found by name, so it appears here as soon as it is on main. Until then the host shows
/// <see cref="Fallback"/>. A page may declare <c>[Parameter] public Action&lt;string&gt; Navigate</c> to switch
/// destination with the rail ids in <see cref="DrnMenuShell.ShellIds"/>.
/// </summary>
public sealed class DrnMenuPageHost : Panel
{
	public string PageId { get; set; }
	public Action<string> Navigate { get; set; }
	// Set on each shell render; a mounted placeholder takes the new actions straight away.
	public DrnMenuPlaceholder.Spec Fallback
	{
		get => fallback;
		set
		{
			fallback = value;
			if ( page is DrnMenuPlaceholder placeholder && placeholder.IsValid() ) placeholder.Page = value;
		}
	}

	private DrnMenuPlaceholder.Spec fallback;
	private string mounted;
	private Panel page;

	public DrnMenuPageHost() => AddClass( "drn-shell-page" );

	internal static string PageTypeName( string id ) =>
		string.IsNullOrEmpty( id ) ? null : "Drn" + char.ToUpperInvariant( id[0] ) + id[1..] + "Page";

	private static TypeDescription Find( string id )
	{
		var name = PageTypeName( id );
		return name == null ? null : Game.TypeLibrary.GetTypes<Panel>().FirstOrDefault( t => t.TargetType.Name == name && !t.IsAbstract );
	}

	/// <summary>True when the owner's Drn&lt;Name&gt;Page for this rail id is compiled in.</summary>
	// The shell asks every hash. Keep only successful names for this assembly generation.
	// Mount still resolves the actual type, and late registrations can satisfy a previous miss.
	[SkipHotload]
	private static readonly HashSet<string> available = new( StringComparer.Ordinal );

	internal static bool Exists( string id )
	{
		if ( available.Contains( id ) ) return true;
		if ( Find( id ) == null ) return false;
		available.Add( id );
		return true;
	}

	public override void Tick()
	{
		base.Tick();
		if ( mounted != PageId || !page.IsValid() || page.IsDeleting ) Mount();
	}

	private void Mount()
	{
		if ( page.IsValid() ) page.Delete( true );
		page = null;
		mounted = PageId;
		if ( string.IsNullOrEmpty( PageId ) ) return;
		var name = PageTypeName( PageId );
		var type = Find( PageId );
		if ( type != null )
		{
			try
			{
				page = type.Create<Panel>();
				var navigate = type.GetProperty( "Navigate" );
				if ( page != null && navigate != null && navigate.PropertyType == typeof( Action<string> ) )
					navigate.SetValue( page, Navigate );
			}
			catch ( Exception error )
			{
				Log.Warning( $"M menu: {name} could not be created ({error.Message}); showing a placeholder." );
				page?.Delete( true );
				page = null;
			}
		}
		page ??= new DrnMenuPlaceholder { Page = Fallback };
		page.AddClass( "drn-shell-page" );
		AddChild( page );
	}
}
