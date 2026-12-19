using DarkRPNext;

// Editor dev session for business contracts (see GameManager.Business.Dev.cs): one offer from the Dev General Store
// to the local player, and the store's own contracts with Test Employee. In memory only; never compiled with SERVER.
public sealed partial class GameManager
{
#if !SERVER
	private List<DrnBusinessContractRow> devContracts;

	private List<DrnBusinessContractRow> DevContracts()
	{
		if ( devContracts is not null ) return devContracts;
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var me = DevLocalAccount;
		var myName = Connection.Local?.DisplayName ?? "You";
		devContracts = new()
		{
			new( Guid.NewGuid(), DevBizStore, "Dev General Store", me, myName, "Deliver 10 crates to the docks", 350, now + 3600, DrnContractState.Offered, "Store Owner" ),
			new( Guid.NewGuid(), DevBizHospital, "City Hospital", me, myName, "Drive a patient to the clinic", 120, now - 600, DrnContractState.Done, "Hospital Chief" ),
			new( Guid.NewGuid(), DevBizStore, "Dev General Store", DevBizEmployee, "Test Employee", "Restock the back room", 200, now + 7200, DrnContractState.Active, myName ),
			new( Guid.NewGuid(), DevBizStore, "Dev General Store", DevBizNurse, "Test Nurse", "Paint the shop sign", 90, now + 1800, DrnContractState.Offered, myName )
		};
		return devContracts;
	}

	/// <summary>Rows for a read, or null with the refusal (as on the host).</summary>
	private IEnumerable<DrnBusinessContractRow> DevContractRows( string business, out DrnBusinessRefusal refusal )
	{
		refusal = DrnBusinessRefusal.None;
		if ( string.IsNullOrEmpty( business ) ) return DevContracts().Where( c => c.Contractor == DevLocalAccount );
		if ( DevFind( business ) is not { } b ) { refusal = DrnBusinessRefusal.NoBusiness; return null; }
		if ( DevRole( b ) is not { } role ) { refusal = DrnBusinessRefusal.NotMember; return null; }
		if ( !DrnBusinessRules.Has( role.Permissions, DrnBusinessPermission.Hire ) ) { refusal = DrnBusinessRefusal.NoPermission; return null; }
		return DevContracts().Where( c => c.BusinessId == business );
	}

	private DrnBusinessRefusal DevContractDo( DevProfile dev, DrnBusinessAction kind, string business, long player, int pay, int minutes, string text )
	{
		var list = DevContracts();
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var me = Connection.Local?.DisplayName ?? "You";
		if ( kind == DrnBusinessAction.ContractOffer )
		{
			if ( DevFind( business ) is not { } b ) return DrnBusinessRefusal.NoBusiness;
			if ( DevRole( b ) is not { } role ) return DrnBusinessRefusal.NotMember;
			if ( !DrnBusinessRules.Has( role.Permissions, DrnBusinessPermission.Hire | DrnBusinessPermission.Withdraw ) ) return DrnBusinessRefusal.NoPermission;
			if ( player != DevBizEmployee && player != DevBizNurse ) return player == DevLocalAccount ? DrnBusinessRefusal.NoPermission : DrnBusinessRefusal.NotOnline;
			if ( pay is <= 0 or > DrnBusinessRules.MaxAmount ) return DrnBusinessRefusal.InvalidAmount;
			if ( minutes is < DrnContractRules.MinMinutes or > DrnContractRules.MaxMinutes ) return DrnBusinessRefusal.OutOfBounds;
			if ( DrnContractRules.CleanTitle( text ) is not { } title ) return DrnBusinessRefusal.InvalidName;
			if ( list.Count( c => c.Contractor == player && DrnContractRules.Open( c.State ) ) >= DrnContractRules.MaxOpenPerContractor ) return DrnBusinessRefusal.OverCap;
			list.Insert( 0, new( Guid.NewGuid(), b.Id, b.Name, player, player == DevBizEmployee ? "Test Employee" : "Test Nurse", title, pay, now + minutes * 60L,
				DrnContractState.Offered, me ) );
			return DrnBusinessRefusal.None;
		}
		var at = Guid.TryParse( text, out var id ) ? list.FindIndex( c => c.Id == id ) : -1;
		if ( at < 0 ) return DrnBusinessRefusal.NoInvite;
		var contract = list[at];
		var mine = contract.Contractor == DevLocalAccount;
		var biz = DevFind( contract.BusinessId );
		var hirer = biz is not null && DevRole( biz ) is { } r && DrnBusinessRules.Has( r.Permissions, DrnBusinessPermission.Hire );
		switch ( kind )
		{
			case DrnBusinessAction.ContractAccept or DrnBusinessAction.ContractDecline:
				if ( !mine || contract.State != DrnContractState.Offered ) return DrnBusinessRefusal.NoInvite;
				list[at] = contract with { State = kind == DrnBusinessAction.ContractAccept ? DrnContractState.Active : DrnContractState.Declined };
				return DrnBusinessRefusal.None;
			case DrnBusinessAction.ContractCancel:
				if ( !mine && !hirer ) return DrnBusinessRefusal.NoPermission;
				if ( !DrnContractRules.Open( contract.State ) ) return DrnBusinessRefusal.NoInvite;
				list[at] = contract with { State = DrnContractState.Cancelled };
				return DrnBusinessRefusal.None;
			case DrnBusinessAction.ContractDone:
				if ( !hirer ) return DrnBusinessRefusal.NoPermission;
				if ( contract.State != DrnContractState.Active ) return DrnBusinessRefusal.NoInvite;
				if ( contract.Pay > biz.Balance ) return DrnBusinessRefusal.NotEnoughFunds;
				biz.Balance -= contract.Pay;
				biz.Log.Insert( 0, new( DrnBusinessLogKind.Contract, contract.Pay, DevLocalAccount, me, contract.Title, now ) );
				list[at] = contract with { State = DrnContractState.Done };
				return DrnBusinessRefusal.None;
			default:
				return DrnBusinessRefusal.Unavailable;
		}
	}
#endif
}
