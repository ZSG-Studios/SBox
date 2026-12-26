/// Kestrel uses Sandbox signals directly, so no addon mount order is required.
[Title( "Kestrel Turret Mount" ), Icon( "track_changes" )]
public sealed class KestrelTurret : Component, Component.IPressable, IPhysgunEvent
{
    [Sync( SyncFlags.FromHost )] public BaseSandboxWeapon Gun { get; private set; }
    [Sync( SyncFlags.FromHost )] public bool Armed { get; private set; }
    [Sync( SyncFlags.FromHost )] public bool Tracking { get; private set; }
    [Sync( SyncFlags.FromHost )] public int Mode { get; private set; }
    [Sync( SyncFlags.FromHost )] public float Pan { get; private set; }
    [Sync( SyncFlags.FromHost )] public float Tilt { get; private set; }

    // Wires pick how the turret is driven, without a Mode wire. A mount placed from Circuit's list starts
    // with it on; one from an older save keeps it off and behaves as it did.
    [Property, Hide, Sync( SyncFlags.FromHost )] public bool EasyWiring { get; set; }

    [Sync( SyncFlags.FromHost )] public float MaxHealth { get; private set; } = 250f;
    [Sync( SyncFlags.FromHost )] public float Health { get; private set; } = 250f;
    float previousHealth = 250f;

    // Switched off by hand: the owner's wires leave it off until Use, or until Enable goes from off to on.
    [Property, Hide, Sync( SyncFlags.FromHost )] public bool HeldOff { get; private set; }

    // Why it is not firing, for the tooltip and Circuit's readout.
    [Sync( SyncFlags.FromHost )] public string Status { get; private set; } = "";

    bool armedByWires;
    bool? enableWas;
    double hitUntil;

    // Native Prop receives damage on the existing two colliders and handles breakage.
    // The weapon has its own network root. Release it before the retainer disappears.
    Prop housing;

    // KestrelStartup registers the Circuit part. A turret asks too, in case a script reload dropped its hook.
    double nextCircuit;
    protected override void OnStart() => KestrelCircuitLoader.Load();

    void ReleaseMount()
    {
        Disarm();
        if ( Gun.IsValid() && !Gun.IsHeld ) TurretGun.Detach( Gun, null );
        ResetMount();
    }

    [SignalInput] public bool Enable { get; set; }
    [SignalInput] public bool Fire { get; set; }
    [Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Bool]
    public SignalOutput Locked { get; set; } = new();
    [Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Bool]
    public SignalOutput Mounted { get; set; } = new();

    GameObject swivel;
    GameObject cradle;
    GameObject mount;
    GameObject target;
    Guid keeper;
    double nextPress;
    double nextScan;
    double alignedSince;
    bool connected;

    // A target or a lock outlasts a break in the line this long. Nothing fires while it is broken.
    const double Patience = 0.5;
    double hiddenSince;
    double brokenSince;
    double lastSlew;
    float panSpeed;
    float tiltSpeed;
    float lastYawGoal;
    float lastTiltGoal;
    float shownPan;
    float shownTilt;

    KestrelDrive command;
    double deadline;
    double lastFire = -1;
    bool reloadHeld;
    int lastMode;
    float range = 1800f;
    Vector3 desiredPoint;
    Vector3 targetPace;
    Vector3 stoodAt;
    GameObject middleOf;
    double middleUntil;
    GameObject shapesOf;
    double shapesUntil;
    Collider[] shapes;
    int aimedAt;
    double paceAt;

    public bool IsMounted => Gun.IsValid();
    // A mounted gun is not held, so Sandbox never runs it dry: never report it as empty.
    public float Ammo => IsMounted ? MathF.Max( Gun.UsesPrimaryClip ? Gun.Clip1 : Gun.Ammo1, 1f ) : 0f;
    public bool Firing => Armed && IsMounted && Time.NowDouble - lastFire < 0.12;
    public GameObject TargetEntity => target.IsValid() ? target : null;
    public Vector3 TargetPosition => desiredPoint;
    public string WeaponName
    {
        get
        {
            if ( !IsMounted ) return "";
            if ( Gun is RevolverWeapon ) return "Revolver";
            if ( Gun is UspWeapon ) return "USP";
            if ( Gun is Colt1911Weapon ) return "Colt 1911";
            if ( Gun is Mp5Weapon ) return "MP5";
            if ( Gun is M4a1Weapon ) return "M4A1";
            if ( Gun is ShotgunWeapon ) return "Shotgun";
            if ( Gun is SniperWeapon ) return "Sniper";
            if ( Gun is RpgWeapon ) return "RPG";
            return Gun.GameObject.Name;
        }
    }

    // Optional host-side adapter. No RPC or implicit arming. A stale connected
    // controller fails closed until refreshed or explicitly disconnected.
    public void Drive( KestrelDrive value )
    {
        if ( !Networking.IsHost ) return;
        if ( (command is null) != (value is null) && Mode % 2 == 1 ) Forget();
        command = value;
        deadline = Time.NowDouble + 0.35;
        if ( value is null ) reloadHeld = false;
    }

    // Owner settings from a host adapter. The mode only changes while disarmed.
    public void Configure( int mode )
    {
        if ( !Networking.IsHost || (Armed && !armedByWires) || mode < 0 || mode > 3 || mode == Mode ) return;
        Mode = mode;
        Forget();
    }

    // Fresh: the goal is another point than last tick, so the step to it is not the target's movement.
    void Slew( float yaw, float pitch, bool fresh = false )
    {
        // Start from rest after any tick that did not turn.
        if ( Time.NowDouble - lastSlew > Time.Delta * 1.5 )
        {
            panSpeed = 0f; tiltSpeed = 0f;
            lastYawGoal = yaw; lastTiltGoal = pitch;
        }
        lastSlew = Time.NowDouble;
        if ( fresh ) { lastYawGoal = yaw; lastTiltGoal = pitch; }
        panSpeed = Track( Turn( 0f, yaw - Pan, 360f ), Turn( 0f, yaw - lastYawGoal, 360f ), panSpeed, 160f, 720f, Time.Delta );
        lastYawGoal = yaw;
        Pan = Turn( Pan, Pan + panSpeed * Time.Delta, 360f );
        tiltSpeed = Track( pitch - Tilt, pitch - lastTiltGoal, tiltSpeed, 105f, 480f, Time.Delta );
        lastTiltGoal = pitch;
        var tilt = Tilt + tiltSpeed * Time.Delta;
        Tilt = KestrelGrip.Travel( Gun, tilt );
        if ( Tilt != tilt ) tiltSpeed = 0f;
        Pose();
        TurretGun.Pose( Gun, mount );
    }

    // Manual modes can look anywhere inside the configured envelope. They
    // can only lock onto an eligible subject under the requested bearing.
    bool Manual( int mode )
    {
        var origin = cradle.WorldPosition;
        float yaw = Pan;
        float pitch = Tilt;
        Vector3 point;
        if ( mode == 2 )
        {
            if ( !command.HasAim ) { Forget(); return false; }
            point = command.AimPosition;
            var delta = point - origin;
            if ( !float.IsFinite( delta.Length ) || delta.Length < 1f || delta.Length > range )
            { Forget(); return false; }
            yaw = Rotation.LookAt( WorldRotation.Inverse * delta.Normal, Vector3.Up ).Angles().yaw;
            pitch = RequiredTilt( point );
        }
        else
        {
            if ( (!command.HasYaw && !command.HasPitch) || !float.IsFinite( command.Yaw ) || !float.IsFinite( command.Pitch ) )
            { Forget(); return false; }
            if ( command.HasYaw ) yaw = command.Yaw % 360f;
            if ( yaw > 180f ) yaw -= 360f;
            if ( yaw < -180f ) yaw += 360f;
            if ( command.HasPitch ) pitch = command.Pitch;
            point = origin + WorldRotation * Rotation.FromYaw( yaw ) * Rotation.FromPitch( pitch ) * Vector3.Forward * range;
        }
        if ( pitch < -68.43f || pitch > 33.36f || KestrelGrip.Travel( Gun, pitch ) != pitch )
        { Forget(); return false; }
        var hit = Scene.Trace.Ray( origin, point ).WithoutTags( "projectile" ).IgnoreGameObjectHierarchy( GameObject )
            .IgnoreGameObjectHierarchy( Gun.GameObject ).Run();
        var candidate = hit.GameObject?.Root;
        if ( candidate != target ) Forget();
        if ( !Visible( candidate ) )
        {
            Forget();
            desiredPoint = point;
            Slew( yaw, pitch );
            return false;
        }
        target = candidate;
        return true;
    }

    GameObject Child( GameObject parent, string name )
    {
        if ( parent.IsValid() )
            foreach ( var node in parent.Children )
                if ( node.Name == name ) return node;
        return null;
    }

    bool Ready()
    {
        if ( mount.IsValid() && swivel.IsValid() && cradle.IsValid() ) return true;
        swivel = Child( GameObject, "Yaw" );
        cradle = Child( swivel, "Cradle" );
        mount = Child( cradle, "Mount" );
        return mount.IsValid();
    }

    string ModeName()
    {
        var group = Mode >= 2 ? "Hostile NPCs + other players" : "Hostile NPCs";
        return group + (Mode % 2 == 1 ? " / Signal" : " / Auto");
    }

    KestrelPartLift lifted;
    Connection holder;
    readonly KestrelPartFollow follow = new();

    // The mount moves with the build it is on. Circuit does the same for its parts, and two of them do no harm.
    public void OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
    {
        // Asked again when another player only aims at it, so the one holding is kept.
        if ( lifted is null ) holder = e.Grabber;
    }

    public void OnPhysgunPickup() => lifted = KestrelPartMount.Lift( GameObject );

    public void OnPhysgunDrop()
    {
        if ( KestrelPartMount.Drop( GameObject, lifted, holder, MayMountOn ) ) follow.Changed();
        lifted = null;
        holder = null;
    }

    bool MayMountOn( GameObject target )
    {
        var player = OwnableExtensions.FindPlayer( target );
        if ( player is not null || target.Root.Tags.Has( "player" ) || ToolMode.IsWorldObject( target ) ) return false;

        return !target.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors ).IsValid() ||
            OwnableExtensions.HasAccess( target, GameObject.Components.Get<Ownable>()?.Owner );
    }

    public bool CanPress( IPressable.Event e ) => Health > 0;
    public bool Pressing( IPressable.Event e ) => false;
    public void Release( IPressable.Event e ) { }
    public bool Press( IPressable.Event e )
    {
        Operate( Input.Down( "duck" ), Input.Down( "run" ) );
        return true;
    }

    public IPressable.Tooltip? GetTooltip( IPressable.Event e )
    {
        var text = "Mount active gun";
        if ( Gun.IsValid() )
        {
            text = Armed ? (Tracking ? "Locked / Disarm" : "Armed / Disarm") : "Safe / Arm";
            if ( Input.Down( "duck" ) ) text = "Detach gun";
            else if ( !Armed && Input.Down( "run" ) ) text = "Change mode";
            text += "  •  " + ModeName();
        }
        if ( Gun.IsValid() && !string.IsNullOrEmpty( Status ) ) text += "  •  " + Status;
        return new IPressable.Tooltip( MathF.Ceiling( Health ).ToString() + "/" + MaxHealth.ToString() + " HP  •  " + text, "track_changes", null );
    }

    void Tell( Connection client, string message )
    {
        Sandbox.UI.Notices.SendNotice( client, "track_changes", Color.White, message, 4f );
    }

    [Rpc.Host]
    public void Operate( bool remove, bool cycle )
    {
        var caller = Rpc.Caller;
        if ( Health <= 0 || caller is null || caller != GameObject.GetComponent<Ownable>()?.Owner || !Active || !Ready() ) return;
        if ( Time.NowDouble < nextPress ) return;
        nextPress = Time.NowDouble + 0.25;
        var player = Player.FindForConnection( caller );
        if ( !player.IsValid() || player.Health <= 0 ) return;
        var eye = player.EyeTransform;
        var sight = Scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 128f )
            .IgnoreGameObjectHierarchy( player.GameObject ).Run();
        if ( sight.StartedSolid || !sight.Hit || sight.GameObject?.Root != GameObject ) return;
        if ( !Gun.IsValid() )
        {
            ResetMount();
            if ( remove || cycle ) return;
            Gun = TurretGun.Attach( player, mount );
            if ( !Gun.IsValid() )
            {
                Tell( caller, "Equip a Sandbox firearm or RPG, then press Use." );
                return;
            }
            Tilt = KestrelGrip.Travel( Gun, Tilt );
            Pose();
            TurretGun.Pose( Gun, mount );
            keeper = caller.Id;
            connected = true;
            Mounted.Emit( this, true, player );
            Tell( caller, command is { OwnerWired: true } && !HeldOff
                ? "Mounted. Your wires arm it, Use switches it off." : "Mounted safe. Use to arm, Run + Use for mode, Duck + Use to detach." );
            return;
        }
        if ( keeper != caller.Id ) return;
        if ( remove )
        {
            Disarm();
            if ( !TurretGun.Detach( Gun, player ) )
            {
                Tell( caller, "Safe. Unable to release the gun." );
                return;
            }
            ResetMount();
            Tell( caller, "Gun detached." );
            return;
        }
        if ( cycle )
        {
            var locked = Armed && !armedByWires;
            if ( !locked )
            {
                Mode = (Mode + 1) % 4;
                Forget();
            }
            Tell( caller, locked ? "Disarm before changing modes." : ModeName() );
            return;
        }
        if ( Armed )
        {
            Disarm();
            HeldOff = command is { Easy: true };
        }
        else
        {
            Armed = true;
            HeldOff = false;
        }
        Tell( caller, (Armed ? "Armed — " : "Safe — ") + ModeName() );
    }

    void SetLock( bool value )
    {
        if ( Tracking == value ) return;
        Tracking = value;
        Locked.Emit( this, value );
    }

    void Forget()
    {
        target = null;
        desiredPoint = Vector3.Zero;
        targetPace = Vector3.Zero;
        paceAt = 0;
        middleOf = null;
        aimedAt = 0;
        alignedSince = 0;
        hiddenSince = 0;
        brokenSince = 0;
        SetLock( false );
    }

    void Disarm()
    {
        Armed = false;
        armedByWires = false;
        lastFire = -1;
        Forget();
    }

    void ResetMount()
    {
        Disarm();
        Gun = null;
        keeper = Guid.Empty;
        if ( connected ) Mounted.Emit( this, false );
        connected = false;
    }

    KestrelGrip grip;
    BaseSandboxWeapon shownGun;

    void RefreshGrip()
    {
        if ( shownGun == Gun && Gun.IsValid() ) return;
        if ( grip is not null ) grip.Clear();
        grip = null;
        shownGun = Gun;
        if ( !Gun.IsValid() ) return;
        grip = KestrelGrip.ForGun( Gun );
        if ( grip is not null ) grip.Show( mount );
    }

    // The mount takes its turn with the other mounted parts, so one that moves with its build costs little.
    protected override void OnEnabled()
    {
        if ( !Networking.IsHost ) return;
        // It keeps its own mass.
        KestrelPartTurns.Shared().Add( this, follow, 0 );
        KestrelPartRunner.Ensure( Scene );
    }

    protected override void OnDisabled()
    {
        KestrelPartTurns.Shared().Remove( this );
        if ( grip is not null ) grip.Clear();
        grip = null;
        shownGun = null;
        if ( !Networking.IsHost ) return;
        ReleaseMount();
    }

    protected override void OnDestroy()
    {
        if ( Networking.IsHost && Gun.IsValid() && !Scene.IsDestroyed )
            ReleaseMount();
    }

    void Pose() => Pose( Pan, Tilt );

    void Pose( float pan, float tilt )
    {
        swivel.LocalRotation = Rotation.FromYaw( pan );
        cradle.LocalRotation = Rotation.FromPitch( KestrelGrip.Travel( Gun, tilt ) );
    }

    // Clients get the angles in network steps; ease between them so the mount does not snap.
    void Follow()
    {
        var part = MathF.Min( 1f, Time.Delta * 20f );
        shownPan = Turn( shownPan, Pan, MathF.Abs( Turn( 0f, Pan - shownPan, 360f ) ) * part );
        shownTilt += (Tilt - shownTilt) * part;
        Pose( shownPan, shownTilt );
    }

    protected override void OnUpdate()
    {
        if ( !Ready() ) return;
        if ( !Networking.IsHost ) Follow();
        if ( Gun.IsValid() || grip is not null ) RefreshGrip();
        if ( Health < previousHealth ) hitUntil = Time.NowDouble + 0.16;
        previousHealth = Health;
        var renderer = cradle.GetComponent<ModelRenderer>();
        if ( renderer.IsValid() )
        {
            var tint = Tracking ? new Color( 1f, 0.32f, 0.24f ) : (Armed ? new Color( 1f, 0.8f, 0.46f ) : Color.White);
            if ( Time.NowDouble < hitUntil ) tint = new Color( 2f, 0.12f, 0.05f );
            if ( renderer.Tint != tint ) renderer.Tint = tint;
        }
    }

    Vector3 AimPoint( GameObject subject )
    {
        var human = subject.GetComponent<Player>();
        if ( human.IsValid() ) return human.EyeTransform.Position - Vector3.Up * 10f;
        if ( Hips( subject ) is { } hips ) return hips.WorldPosition;
        return subject.GetComponent<Sandbox.Npcs.CombatNpc.CombatNpc>().EyePosition - Vector3.Up * 10f;
    }

    // Knocked down, an NPC is a ragdoll lying away from where it was hit, while its eyes stay over that spot.
    // The ragdoll's first body is the hips. Nothing once it stands again.
    static Rigidbody Hips( GameObject subject )
    {
        var ragdoll = subject.GetComponentInChildren<ModelPhysics>();
        if ( !ragdoll.IsValid() || ragdoll.Bodies.Count == 0 ) return null;
        var hips = ragdoll.Bodies[0].Component;
        return hips.IsValid() ? hips : null;
    }

    // Account for the bore sitting above the trunnion. Measuring from the
    // current muzzle instead would vary the reach test as the cradle turns.
    float RequiredTilt( Vector3 point )
    {
        var offset = point - cradle.WorldPosition;
        var height = Vector3.Dot( Gun.AimRay.Position - cradle.WorldPosition, cradle.WorldRotation.Up );
        var angle = Rotation.LookAt( WorldRotation.Inverse * offset.Normal, Vector3.Up ).Angles();
        return angle.pitch + MathF.Asin( Math.Clamp( height / offset.Length, -1f, 1f ) ) * 57.29578f;
    }

    bool TargetsPlayers => PlayersAllowed( command?.HasPlayers == true, command?.Players == true, command?.HasFilter == true, Mode );

    // A wired "TargetPlayers" decides. Otherwise wiring a filter is the choice to target whom it lets
    // through, and with neither the mode decides.
    public static bool PlayersAllowed( bool wired, bool value, bool filtered, int mode ) =>
        wired ? value : filtered || mode >= 2;

    // Circuit publishes the Player Filter's rule. An older Circuit has none, and then nobody passes.
    static bool Passes( GameObject filter, GameObject subject ) => filter.IsValid() &&
        Game.Scripting.Globals.Get<System.Func<GameObject, GameObject, bool>>( "buildkit.circuit.v1.filter", null )?.Invoke( filter, subject ) == true;

    // Easy wiring: what a wired input asks for when no Mode is wired.
    public static int EasyMode( bool target, bool aim, bool angles ) => target ? 1 : aim ? 2 : angles ? 3 : 0;

    bool Visible( GameObject subject ) => Eligible( subject ) && Sighted( subject, false, out _, out _ );

    // Its own rocket, or any other shot in flight, is not cover.
    // Where to aim: the head if the mount can see it, else the middle of the body, which a target that is
    // tipped over, ducked or half behind something still shows. A change to the body is kept for half a
    // second while it stays in sight, so an edge of cover does not swing the aim up and down every tick.
    bool Look( GameObject subject, out Vector3 point )
    {
        var held = subject == middleOf && Time.NowDouble < middleUntil;
        var seen = Sighted( subject, held, out point, out var middle );
        if ( seen && middle && !held ) { middleOf = subject; middleUntil = Time.NowDouble + 0.5; }
        return seen;
    }

    // Two looks at most: the head and then the body, or the other way round.
    bool Sighted( GameObject subject, bool middleFirst, out Vector3 point, out bool middle )
    {
        middle = middleFirst;
        point = middle ? Middle( subject ) : AimPoint( subject );
        if ( Clear( subject, point ) ) return true;
        middle = !middle;
        point = middle ? Middle( subject ) : AimPoint( subject );
        return Clear( subject, point );
    }

    // The middle of what can be hit. The bounds of the whole object also take in whatever it carries or sets off,
    // and their middle can lie far from the body, out in the air.
    Vector3 Middle( GameObject subject )
    {
        // This runs every tick while the head is hidden, so the colliders are looked up once a second.
        if ( subject != shapesOf || Time.NowDouble >= shapesUntil )
        {
            shapesOf = subject;
            shapesUntil = Time.NowDouble + 1;
            shapes = subject.GetComponentsInChildren<Collider>().ToArray();
        }
        BBox? all = null;
        foreach ( var shape in shapes )
        {
            if ( !shape.IsValid() || !shape.Active || shape.IsTrigger ) continue;
            var one = shape.GetWorldBounds();
            all = all is { } so ? so.AddBBox( one ) : one;
        }
        return all?.Center ?? subject.GetBounds().Center;
    }

    bool Clear( GameObject subject, Vector3 point )
    {
        var trace = Scene.Trace.Ray( mount.WorldPosition, point ).WithoutTags( "projectile" )
            .IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( Gun.GameObject ).Run();
        return !trace.StartedSolid && trace.Hit && trace.GameObject?.Root == subject.Root;
    }

    // Everything but the line of sight. What fails here is dropped at once.
    bool Eligible( GameObject subject )
    {
        if ( !subject.IsValid() || !subject.Active ) return false;
        var human = subject.GetComponent<Player>();
        if ( human.IsValid() )
        {
            if ( !TargetsPlayers || human.Health <= 0 || human.Network.Owner is null || human.Network.Owner.Id == keeper ) return false;
            if ( command is { HasFilter: true } && !Passes( command.Filter, subject ) ) return false;
        }
        else
        {
            var npc = subject.GetComponent<Sandbox.Npcs.CombatNpc.CombatNpc>();
            if ( !npc.IsValid() || npc.Friendly || npc.Health <= 0 ) return false;
        }
        var point = AimPoint( subject );
        var offset = point - mount.WorldPosition;
        var minimum = Gun is RpgWeapon ? 512f : 48f;
        if ( offset.Length < minimum || offset.Length > range ) return false;
        var elevation = Vector3.Dot( offset.Normal, WorldRotation.Up );
        if ( elevation < -0.55f || elevation > 0.93f ) return false;
        var pitch = RequiredTilt( point );
        return KestrelGrip.Travel( Gun, pitch ) == pitch;
    }

    void Consider( GameObject candidate )
    {
        if ( target.IsValid() && (candidate.WorldPosition - WorldPosition).Length >= (target.WorldPosition - WorldPosition).Length ) return;
        if ( Visible( candidate ) ) target = candidate;
    }

    void Seek()
    {
        nextScan = Time.NowDouble + 0.2;
        foreach ( var npc in Scene.GetAllComponents<Sandbox.Npcs.CombatNpc.CombatNpc>() )
            Consider( npc.GameObject );
        if ( TargetsPlayers )
            foreach ( var player in Scene.GetAllComponents<Player>() ) Consider( player.GameObject );
    }

    // The owner's wires stand in for the Use that arms, and take their arming back when they stop.
    void ArmByWires( bool alive )
    {
        var enableWired = command is { EnableWired: true };
        if ( enableWired && Released( enableWas, command.Enable ) ) HeldOff = false;
        enableWas = enableWired ? command.Enable : null;
        var wires = command is { OwnerWired: true } && Time.NowDouble <= deadline;
        if ( WiresArm( wires, HeldOff, enableWired && !command.Enable, alive ) )
        {
            if ( Armed ) return;
            Armed = true;
            armedByWires = true;
        }
        else if ( armedByWires ) Disarm();
    }

    public static bool WiresArm( bool wires, bool heldOff, bool enableOff, bool alive ) => wires && !heldOff && !enableOff && alive;

    // Only a wired Enable seen off and then on lifts a hand switch-off; the first value after a load does not.
    public static bool Released( bool? was, bool now ) => was == false && now;

    void Report()
    {
        var reason = !Gun.IsValid() ? "" : Why( Armed, HeldOff,
            command is { EnableWired: true, Enable: false } || (command is null && Mode % 2 == 1 && !Enable),
            command is { HoldFire: true } || command is { Rest: true }, command is { HasFilter: true }, target.IsValid(),
            (Mode % 2 == 1 || command is { Easy: true }) && !(command?.Fire ?? Fire) );
        if ( Status != reason ) Status = reason;
    }

    public static string Why( bool armed, bool heldOff, bool enableOff, bool held, bool filtered, bool target, bool noFire ) =>
        !armed && heldOff ? "Switched off by hand" : enableOff ? "Enable is off" : !armed ? "Not armed" : held ? "Held" :
        !target ? (filtered ? "No target the filter lets through" : "No target") : noFire ? "Waiting for Fire" : "";

    public static bool Permit( bool armed, bool tracking, bool wired, bool power, bool trigger )
    {
        return armed && tracking && (!wired || (power && trigger));
    }

    // The new turning speed: it builds up and brakes by at most "accel", and never carries past the goal.
    public static float Ease( float distance, float speed, float max, float accel, float step )
    {
        var far = MathF.Abs( distance );
        var wanted = MathF.Min( max, MathF.Sqrt( 2f * accel * far ) );
        if ( distance < 0f ) wanted = -wanted;
        var next = speed + Math.Clamp( wanted - speed, -accel * step, accel * step );
        // Within a hundredth of a degree counts as there, whichever way the rounding left it.
        return (next * distance >= 0f || far < 0.01f) && MathF.Abs( next ) * step > far ? distance / step : next;
    }

    // Keeps pace with a moving goal and eases only what is left between them, so following it leaves no lag.
    // "gap" is from here to the goal, "move" how far the goal went since the last tick. More than the top
    // speed can cover is a new goal, not a moving one.
    public static float Track( float gap, float move, float speed, float max, float accel, float step )
    {
        if ( MathF.Abs( move ) > max * step * 1.01f ) move = 0f;
        var pace = move / step;
        var next = pace + Ease( Turn( 0f, gap - move, 360f ), speed - pace, max, accel, step );
        return Math.Clamp( next, -max, max );
    }

    public static bool Expired( double since, double now ) => since > 0 && now - since > Patience;

    public static float Turn( float current, float desired, float step )
    {
        var distance = desired - current;
        if ( distance > 180f ) distance -= 360f;
        if ( distance < -180f ) distance += 360f;
        var result = current + Math.Clamp( distance, -step, step );
        if ( result > 180f ) result -= 360f;
        if ( result < -180f ) result += 360f;
        return result;
    }

    protected override void OnFixedUpdate()
    {
        if ( Time.NowDouble >= nextCircuit )
        {
            nextCircuit = Time.NowDouble + 1;
            KestrelCircuitLoader.Load();
        }
        if ( !Networking.IsHost || !Ready() ) return;
        Report();
        // Consume even ignored edges. Arming or restoring power cannot replay a held request.
        var reload = command is not null && command.Reload;
        var rising = reload && !reloadHeld;
        reloadHeld = reload;
        if ( !housing.IsValid() ) housing = GameObject.GetComponent<Prop>();
        if ( housing.IsValid() && Health != housing.Health ) Health = housing.Health;
        if ( Health <= 0 )
        {
            if ( Gun.IsValid() ) ReleaseMount();
            return;
        }
        if ( !Gun.IsValid() )
        {
            if ( connected ) ResetMount();
            return;
        }
        var owner = GameObject.GetComponent<Ownable>()?.Owner;
        if ( owner is null || owner.Id != keeper || !TurretGun.Connected( Gun, GameObject ) )
        {
            Disarm();
            if ( Gun.IsHeld || TurretGun.Detach( Gun, null ) ) ResetMount();
            return;
        }
        var player = Player.FindForConnection( owner );
        if ( !player.IsValid() || player.Health <= 0 ) Disarm();
        TurretGun.Pose( Gun, mount );
        ArmByWires( player.IsValid() && player.Health > 0 );
        if ( command is { Rest: true } )
        {
            Forget();
            Slew( 0f, 0f );
            return;
        }
        var wired = Mode % 2 == 1 || command is { Easy: true };
        var remote = wired && command is not null;
        var power = remote ? command.Enable && Time.NowDouble <= deadline : Enable;
        var trigger = remote ? command.Fire : Fire;
        var control = remote ? command.TargetingMode : 0;
        range = command is not null && (remote || command.RangeAlways) && command.TargetRange > 0
            ? MathF.Min( command.TargetRange, 1800f ) : 1800f;
        if ( control != lastMode ) { Forget(); lastMode = control; }
        if ( !Armed || (wired && !power) || control < 0 || control > 3 )
        {
            Forget();
            return;
        }
        if ( remote && rising && Gun.CanReload() ) Gun.Reload();
        if ( control == 1 )
        {
            var specified = command.HasTarget && command.TargetEntity.IsValid() ? command.TargetEntity.Root : null;
            if ( target != specified ) Forget();
            if ( !Eligible( specified ) ) { Forget(); return; }
            if ( !target.IsValid() )
            {
                if ( !Sighted( specified, false, out _, out _ ) ) return;
                target = specified;
            }
        }
        else if ( control >= 2 )
        {
            if ( !Manual( control ) ) return;
        }
        else if ( !Eligible( target ) || Expired( hiddenSince, Time.NowDouble ) )
        {
            Forget();
            if ( Time.NowDouble < nextScan ) return;
            Seek();
            if ( !target.IsValid() ) return;
        }
        var seen = Look( target, out var at );
        var fresh = false;
        if ( seen )
        {
            // Head, middle of the body or a knocked down body's hips.
            var aimed = at != AimPoint( target ) ? 1 : Hips( target ).IsValid() ? 2 : 0;
            fresh = aimed != aimedAt;
            aimedAt = aimed;
            // The target's pace, from where it stood a tick apart, so a change between head and body is not movement.
            // A jump no target makes is not a pace.
            var stands = target.WorldPosition;
            var moved = hiddenSince == 0 && Time.NowDouble - paceAt < Time.Delta * 1.5 ? (stands - stoodAt) / Time.Delta : Vector3.Zero;
            stoodAt = stands;
            targetPace = moved.Length < 2000f ? moved : Vector3.Zero;
            paceAt = Time.NowDouble;
            desiredPoint = at;
            hiddenSince = 0;
        }
        else
        {
            if ( hiddenSince == 0 ) hiddenSince = Time.NowDouble;
            else if ( Expired( hiddenSince, Time.NowDouble ) ) { Forget(); return; }
            // Behind cover for a moment: swing on at the pace it was last seen moving. Where it is now is not read.
            desiredPoint += targetPace * Time.Delta;
        }
        var point = desiredPoint;
        var local = WorldRotation.Inverse * (point - Gun.AimRay.Position).Normal;
        var bearing = Rotation.LookAt( local, Vector3.Up ).Angles();
        Slew( bearing.yaw, RequiredTilt( point ), fresh );
        var muzzle = Gun.AimRay;
        var forward = muzzle.Forward;
        var obstruction = Scene.Trace.Ray( mount.WorldPosition, muzzle.Position ).WithoutTags( "projectile" )
            .IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( Gun.GameObject ).Run();
        var distance = (point - muzzle.Position).Length;
        var path = Scene.Trace.Ray( muzzle.Position, muzzle.Position + forward * (distance + 24f) ).WithoutTags( "projectile" )
            .IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( Gun.GameObject ).Run();
        if ( !seen || obstruction.Hit || obstruction.StartedSolid || Vector3.Dot( forward, (point - muzzle.Position).Normal ) < 0.9998f ||
            path.StartedSolid || !path.Hit || path.GameObject?.Root != target.Root )
        {
            // Never fires from here. A lock already won waits out a short break; an unfinished one starts over.
            if ( brokenSince == 0 ) brokenSince = Time.NowDouble;
            if ( !Tracking || Expired( brokenSince, Time.NowDouble ) )
            {
                alignedSince = 0;
                SetLock( false );
            }
            return;
        }
        brokenSince = 0;
        if ( alignedSince == 0 ) alignedSince = Time.NowDouble;
        SetLock( Time.NowDouble - alignedSince >= 0.2 );
        if ( Gun.IsValid() && !Gun.IsReloading && command is not { HoldFire: true } && Permit( Armed, Tracking, wired, power, trigger ) && TurretGun.Fire( Gun, mount, player ) )
            lastFire = Time.NowDouble;
    }
}

public sealed class KestrelDrive
{
    public bool Enable, Fire, Reload, HasAim, HasYaw, HasPitch, HasTarget;
    public bool OwnerWired, EnableWired;
    public bool Easy, RangeAlways, HoldFire, Rest, HasFilter, HasPlayers, Players;
    public GameObject Filter;
    public Vector3 AimPosition;
    public GameObject TargetEntity;
    public float Yaw, Pitch, TargetRange;
    public int TargetingMode;
}
