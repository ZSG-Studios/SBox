// RealTimeUntil stand-in for AddonSettingsResource (its 10 s cache). True once the deadline has passed, as in the engine.
readonly struct RealTimeUntil
{
    private readonly double deadline;
    private RealTimeUntil( double deadline ) => this.deadline = deadline;
    public static implicit operator RealTimeUntil( float seconds ) => new( RealTime.NowDouble + seconds );
    public static implicit operator bool( RealTimeUntil timer ) => RealTime.NowDouble >= timer.deadline;
}
