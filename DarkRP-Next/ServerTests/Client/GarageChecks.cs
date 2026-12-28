using Sandbox.UI;

public readonly partial record struct Vector3
{
    public static Vector3 Zero => default;
    public Vector3 WithZ(float z) => new(X,Y,z);
    public static float Dot(Vector3 a,Vector3 b) => a.X*b.X + a.Y*b.Y + a.Z*b.Z;
    public bool IsNearZeroLength => Dot(this,this) < 1e-12f;
    public Vector3 Normal => IsNearZeroLength ? Zero : this * (1f / MathF.Sqrt(Dot(this,this)));
}

public sealed partial class GameManager
{
    internal void AssignmentChanged(Guid recipient) => ReceiveGarageAssignment(recipient,true);
    private (string Vehicle,Guid Token) ownedLocationQuery;
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestOwnedLocation(string id,Guid request,bool capture = true) => ownedLocationQuery = (id,request);
    private (string Vehicle,Guid Token) ownedSeatQuery;
    private (int Minimum,Guid Token) ownedRideQuery;
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestOwnedSeats(string id,Guid request,bool capture = true) => ownedSeatQuery = (id,request);
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestNearestOwnedRide(int passengers,Guid request,bool capture = true) => ownedRideQuery = (passengers,request);

    private (string Vehicle,Guid Token) parkedCapacityQuery;
    private (int Minimum,Guid Token) parkedRideQuery;
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestOwnedParkedCapacity(string id,Guid request,bool capture = true) => parkedCapacityQuery = (id,request);
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestNearestParkedRide(int passengers,Guid request,bool capture = true) => parkedRideQuery = (passengers,request);

    internal void CheckGarageChanges(Connection local,Action<bool,string> check)
    {
        var original = LocalGarageRevision;
        var visit = DarkRPNext.Api.GarageActions.CaptureGarageVisit();
        ReceiveGarageAssignment(Guid.NewGuid(),true);
        ReceiveGarageGuestGrant(local.Id,3,Guid.Empty);
        ReceiveGarageGuestRevoked(Guid.Empty);
        var scene = Game.ActiveScene;
        try
        {
            Game.ActiveScene = new();
            ReceiveGarageGuestReturned(local.Id);
        }
        finally { Game.ActiveScene = scene; }
        check(visit() && ReferenceEquals(original,LocalGarageRevision) && privateReplies == null,
            "wrong recipient, invalid duration and stale scene do not retire a garage visit");
        var replacement = new Connection(local.SteamId.Value) { Id = local.Id };
        Connection.Local = replacement;
        try
        {
            ReceiveGaragePassEnded(local.Id);
            check(!visit() && ReferenceEquals(original,LocalGarageRevision),"same-ID local outside roster cannot receive a notice");
        }
        finally { Connection.Local = local; }

        void Changed(Action notify)
        {
            var before = LocalGarageRevision;
            var current = DarkRPNext.Api.GarageActions.CaptureGarageVisit();
            check(current(),"garage visit begins current");
            notify();
            check(!current() && !ReferenceEquals(before,LocalGarageRevision) && privateReplies != null,
                "private change invalidates the preceding garage visit");
        }
        var vehicle = Guid.NewGuid().ToString("N");
        var seats = new List<(bool,int,int)>();
        var rides = new List<(string,int,int)>();
        void Seat(bool driver,int free,int total) => seats.Add((driver,free,total));
        void Ride(string id,int free,int total) => rides.Add((id,free,total));
        check(DarkRPNext.Api.VehicleActions.TryRequestOwnedSeats(vehicle,Seat,out var oldSeats)
            && ownedSeatQuery.Vehicle == vehicle && ownedSeatQuery.Token != Guid.Empty,"request one exact owner seat snapshot");
        check(DarkRPNext.Api.VehicleActions.TryRequestNearestOwnedRide(2,Ride,out var oldRide)
            && ownedRideQuery.Minimum == 2 && ownedRideQuery.Token != Guid.Empty,"request nearest ride for two");
        var priorSeats = ownedSeatQuery.Token;
        var priorRide = ownedRideQuery.Token;
        Changed(() => ReceiveGarageAssignment(local.Id,true));
        ReceiveOwnedSeats(local.Id,priorSeats,true,2,3);
        ReceiveNearestOwnedRide(local.Id,priorRide,vehicle,2,3);
        oldSeats.Dispose();
        oldRide.Dispose();
        check(DarkRPNext.Api.VehicleActions.TryRequestOwnedSeats(vehicle,Seat,out var freshSeats),"fresh seat query");
        check(DarkRPNext.Api.VehicleActions.TryRequestNearestOwnedRide(2,Ride,out var freshRide),"fresh ride query");
        ReceiveOwnedSeats(Guid.NewGuid(),ownedSeatQuery.Token,true,2,3);
        ReceiveNearestOwnedRide(Guid.NewGuid(),ownedRideQuery.Token,vehicle,2,3);
        ReceiveOwnedSeats(local.Id,priorSeats,false,-1,-1);
        ReceiveNearestOwnedRide(local.Id,priorRide,"",0,0);
        check(seats.Count == 0 && rides.Count == 0,"retired garage, old nonce and foreign recipient remain silent");
        ReceiveOwnedSeats(local.Id,ownedSeatQuery.Token,false,1,3);
        ReceiveNearestOwnedRide(local.Id,ownedRideQuery.Token,vehicle,2,3);
        ReceiveOwnedSeats(local.Id,ownedSeatQuery.Token,false,-1,-1);
        ReceiveNearestOwnedRide(local.Id,ownedRideQuery.Token,"",0,0);
        check(seats.Single() == (false,1,3) && rides.Single() == (vehicle,2,3),"fresh private seat and ride callbacks complete once");
        freshSeats.Dispose();
        freshRide.Dispose();
        void CheckSeatFocus(bool matchingWhileBlurred)
        {
            var capacities = new List<int>();
            var parked = new List<(string,int)>();
            var before = (seats.Count,rides.Count);
            check(DarkRPNext.Api.VehicleActions.TryRequestOwnedSeats(vehicle,Seat,out var seatHandle),"active seat focus request");
            check(DarkRPNext.Api.VehicleActions.TryRequestNearestOwnedRide(2,Ride,out var rideHandle),"active ride focus request");
            check(DarkRPNext.Api.VehicleActions.TryRequestOwnedParkedCapacity(vehicle,capacities.Add,out var capacityHandle),
                "parked capacity focus request");
            check(DarkRPNext.Api.VehicleActions.TryRequestNearestParkedRide(2,(key,total) => parked.Add((key,total)),out var parkedHandle),
                "parked ride focus request");
            var tokens = new[] { ownedSeatQuery.Token,ownedRideQuery.Token,parkedCapacityQuery.Token,parkedRideQuery.Token };
            check(parkedCapacityQuery.Vehicle == vehicle && parkedRideQuery.Minimum == 2
                && !tokens.Contains(Guid.Empty) && tokens.Distinct().Count() == 4,"each seat lookup has a distinct request");
            void Deliver(bool match)
            {
                Guid Token(int index) => match ? tokens[index] : tokens[(index+1)%tokens.Length];
                ReceiveOwnedSeats(local.Id,Token(0),true,2,3);
                ReceiveNearestOwnedRide(local.Id,Token(1),vehicle,2,3);
                ReceiveOwnedParkedCapacity(local.Id,Token(2),3);
                ReceiveNearestParkedRide(local.Id,Token(3),vehicle,3);
            }
            var focused = Application.IsFocused;
            try
            {
                Application.IsFocused = false;
                Deliver(matchingWhileBlurred);
                check(before == (seats.Count,rides.Count) && capacities.Count == 0 && parked.Count == 0,
                    "no seat delivery while unfocused");
                Application.IsFocused = true;
                Deliver(true);
                Deliver(true);
                check(matchingWhileBlurred
                    ? before == (seats.Count,rides.Count) && capacities.Count == 0 && parked.Count == 0
                    : seats.Skip(before.Item1).Single() == (true,2,3) && rides.Skip(before.Item2).Single() == (vehicle,2,3)
                        && capacities.Single() == 3 && parked.Single() == (vehicle,3),
                    "only unrelated nonces during focus loss preserve one matching delivery after refocus");
            }
            finally
            {
                Application.IsFocused = focused;
                seatHandle.Dispose();
                rideHandle.Dispose();
                capacityHandle.Dispose();
                parkedHandle.Dispose();
            }
        }
        CheckSeatFocus(false);
        CheckSeatFocus(true);
        var locations = new List<(string,int)>();
        void Located(string direction,int distance) => locations.Add((direction,distance));
        Guid Locate(string root,out IDisposable subscription)
        {
            var previous = ownedLocationQuery.Token;
            check(DarkRPNext.Api.VehicleActions.TryRequestOwnedLocation(root,Located,out subscription)
                && ownedLocationQuery.Vehicle == root && ownedLocationQuery.Token != Guid.Empty && ownedLocationQuery.Token != previous,
                "one fresh private location query for the selected vehicle");
            return ownedLocationQuery.Token;
        }
        check(!DarkRPNext.Api.VehicleActions.TryRequestOwnedLocation("",Located,out _) && ownedLocationQuery.Token == Guid.Empty,
            "missing vehicle reference stays local");
        var oldLocation = Locate(vehicle,out var oldLookup);
        Changed(() => ReceiveGarageAssignment(local.Id,false));
        ReceiveOwnedLocation(local.Id,oldLocation,"near",17);
        oldLookup.Dispose();
        var missingLocation = Locate(vehicle,out var missingLookup);
        ReceiveOwnedLocation(Guid.NewGuid(),missingLocation,"north",257);
        ReceiveOwnedLocation(local.Id,missingLocation,"",0);
        ReceiveOwnedLocation(local.Id,missingLocation,"1,2,3",4);
        ReceiveOwnedLocation(local.Id,missingLocation,"",-1);
        ReceiveOwnedLocation(local.Id,missingLocation,"east",300);
        missingLookup.Dispose();
        check(locations.Single() == ("",-1),"only a current unavailable location reaches the caller once");
        var deselected = Locate(vehicle,out var previousLookup);
        previousLookup.Dispose();
        var selected = Locate(Guid.NewGuid().ToString("N"),out var latestLookup);
        ReceiveOwnedLocation(local.Id,deselected,"west",450);
        ReceiveOwnedLocation(local.Id,selected,"south",257);
        latestLookup.Dispose();
        check(locations.Count == 2 && locations.Last() == ("south",257),"changing selection retires the old vehicle direction");
        Changed(() => ReceiveGarageGuestGrant(local.Id,0,Guid.Empty));
        Changed(() => ReceiveGarageGuestGrant(local.Id,2,Guid.NewGuid()));
        Changed(() => ReceiveGarageGuestGrant(local.Id,10,Guid.NewGuid()));
        Changed(() => ReceiveGarageGuestRevoked(local.Id));
        Changed(() => ReceiveGarageGuestReturned(local.Id));
        Changed(() => ReceiveGaragePassEnded(local.Id));
        privateReplies.ForceDestroy();
    }

    internal readonly List<(bool Issued,bool French,Guid Request)> NextPassReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestNextBorrowedChoice(bool french,Guid request,bool capture = true) =>
        NextPassReads.Add((false,french,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestNextIssuedChoice(bool french,Guid request,bool capture = true) =>
        NextPassReads.Add((true,french,request));
    internal readonly List<(bool Minute,int Passengers,Guid Request)> BorrowedSeatReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestNearestBorrowedMinuteSnapshot(int passengers,Guid request,bool capture = true) =>
        BorrowedSeatReads.Add((true,passengers,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestNearestBorrowedSeatSnapshot(int passengers,Guid request,bool capture = true) =>
        BorrowedSeatReads.Add((false,passengers,request));
    internal void DeliverNearestBorrowed(Guid recipient,Guid request,string reference) =>
        ReceiveNearestBorrowedPassChoice(recipient,request,reference);
    internal readonly List<(bool Timed,int Page,bool French,Guid Request)> ScopedBorrowedReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestTimedBorrowedChoicePage(int page,bool french,Guid request,bool capture = true) =>
        ScopedBorrowedReads.Add((true,page,french,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestSessionBorrowedChoicePage(int page,bool french,Guid request,bool capture = true) =>
        ScopedBorrowedReads.Add((false,page,french,request));
    internal readonly List<(string Id,Guid Request)> IssuedDurationReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestIssuedPassWindow(string vehicleId,Guid request,bool capture = true) =>
        IssuedDurationReads.Add((vehicleId,request));
    internal void DeliverIssuedDuration(Guid recipient,Guid request,int seconds) =>
        ReceiveIssuedPassWindow(recipient,request,seconds);
    internal readonly List<(int Page,bool French,Guid Request)> BorrowedReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestBorrowedPassChoicePage(int page,bool french,Guid request,bool capture = true) =>
        BorrowedReads.Add((page,french,request));
    internal void DeliverBorrowed(Guid recipient,Guid token,string first) =>
        ReceiveBorrowedPassChoices(recipient,token,first,"","");

    // Capture the empty host RPC boundary while retaining both shared request overloads.
    internal readonly List<(string Term,bool Parked,int Page,bool French,Guid Request)> ModelReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestGarageModelChoicePage(string term,bool parked,int page,bool french,Guid request,bool capture = true) =>
        ModelReads.Add((term,parked,page,french,request));
    internal void DeliverModels(Guid recipient,Guid request,string first,string second = "",string third = "") =>
        ReceiveGarageModelChoices(recipient,request,first,second,third);
    internal readonly List<(int Page,bool French)> TitleReads = [];
    internal readonly List<(string Id,Guid Request,bool French)> ExactTitles = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestGarageTitle(string id,Guid request,bool french,bool capture = true) =>
        ExactTitles.Add((id,request,french));
    internal void DeliverTitle(Guid recipient,Guid request,string id,string title) =>
        ReceiveGarageTitle(recipient,request,id,title);
    internal readonly List<(string Id,Guid Request)> ActiveReviews = [];
    internal readonly List<(string Id,Guid Token,Guid Request)> ActiveRemovals = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestActiveGuestReview(string id,Guid request,bool capture = true) => ActiveReviews.Add((id,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ConfirmPersonalActiveGuestRevoke(string id,Guid token,Guid request,bool capture = true) =>
        ActiveRemovals.Add((id,token,request));
    internal void ActiveReply(Guid recipient,Guid request,string id,Guid token) =>
        ReceiveActiveGuestReview(recipient,request,id,token);
    internal readonly List<(string Id,Guid Request)> ParkedReviews = [];
    internal readonly List<(string Id,Guid Token,Guid Request)> ReviewedRemovals = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestParkedGuestReview(string id,Guid request,bool capture = true) => ParkedReviews.Add((id,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ConfirmPersonalParkedGuestRevoke(string id,Guid token,Guid request,bool capture = true) =>
        ReviewedRemovals.Add((id,token,request));
    internal void ReviewReply(Guid recipient,Guid request,string id,Guid token) =>
        ReceiveParkedGuestReview(recipient,request,id,token);
    internal readonly List<(string Id,Guid Request)> ParkedRemovals = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RevokePersonalParkedGuest(string id,Guid request,bool capture = true) => ParkedRemovals.Add((id,request));
    internal readonly List<(string Account,Guid Request)> DriverRemovals = [];
    internal readonly List<(string Account,Guid Request)> IssuedReads = [];
    internal readonly List<(Guid Token,Guid Request)> IssuedConfirms = [];
    internal readonly List<Guid> ReturnReads = [];
    internal readonly List<(Guid Token,Guid Request)> ReturnConfirms = [];
    internal readonly List<Guid> LegacyBulk = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestBorrowedReturnReview(Guid request,bool capture = true) => ReturnReads.Add(request);
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ConfirmPersonalBorrowedReturn(Guid token,Guid request,bool capture = true) => ReturnConfirms.Add((token,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RevokePersonalGarageGuests(Guid request,bool capture = true) => LegacyBulk.Add(request);
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReturnPersonalGaragePasses(Guid request,bool capture = true) => LegacyBulk.Add(request);
    internal void ReturnReply(Guid recipient,Guid request,Guid token,int count) =>
        ReceiveBorrowedReturn(recipient,request,token,count);
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestDriverRevocationReview(string account,Guid request,bool capture = true) => IssuedReads.Add((account,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestIssuedRevocationReview(Guid request,bool capture = true) => IssuedReads.Add((null,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ConfirmPersonalIssuedRevocation(Guid token,Guid request,bool capture = true) => IssuedConfirms.Add((token,request));
    internal void IssuedReply(Guid recipient,Guid request,Guid token,int count) =>
        ReceiveIssuedRevocation(recipient,request,token,count);
    internal readonly List<(string Id,string Account,Guid Request,int Minutes)> GuestGrants = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestPersonalShortGarageGuest(string id,string account,Guid request,bool capture = true) =>
        GuestGrants.Add((id,account,request,2));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestPersonalTimedGarageGuest(string id,string account,Guid request,bool capture = true) =>
        GuestGrants.Add((id,account,request,10));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestPersonalGarageGuest(string id,string account,bool revoke,Guid request,bool capture = true) =>
        GuestGrants.Add((id,account,request,0));
    internal void GrantReply(Guid recipient,Guid request,string status = "granted") => ReceiveGarageGuest(recipient,request,status);
    internal readonly List<(string Id,bool Locked,Guid Request)> LockCalls = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void SetPersonalGarageGuestLock(string id,bool locked,Guid request,bool capture = true) =>
        LockCalls.Add((id,locked,request));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RevokePersonalGarageDriver(string account,Guid request,bool capture = true) =>
        DriverRemovals.Add((account,request));
    internal void DriverReply(Guid recipient,Guid request) => ReceiveGarageGuest(recipient,request,"revoked");
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestGarageTitles(int page,bool french,bool capture = true) => TitleReads.Add((page,french));
    internal readonly List<(int Passengers,bool Parked,int Page,Guid Request)> SeatReads = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestGarageSeatChoicePage(int passengers,bool parked,int page,bool french,Guid request,bool capture = true) =>
        SeatReads.Add((passengers,parked,page,request));
    internal readonly List<Guid> ShareableRequests = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestNearestUnlockedGarageSnapshot(Guid request,bool capture = true) => ShareableRequests.Add(request);
    internal void DeliverShareable(Guid recipient,Guid request,string id) => ReceiveNearestGarageChoice(recipient,request,id);
    internal readonly List<(string Action,string Id,Guid Request)> GarageCalls = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestPersonalGarage(string action,string id,Guid request,bool capture = true) =>
        GarageCalls.Add((action,id,request));

    internal void DeliverGarage(Guid recipient,Guid request,string rows,string status = "list") =>
        ReceiveGarage(recipient,status,rows,request);
}
