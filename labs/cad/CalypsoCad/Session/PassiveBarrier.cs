namespace CalypsoCad.Session;

// Independent pressure capsule senses an uncontrolled loss on a protected
// zone. Neither a motor nor an electronic interlock is part of the trip path.
internal static class PassiveBarrier
{
    public static BarrierState Step(BarrierState state, bool pressureFault=false,
        bool releaseCatch=false, bool equalized=false, bool inspect=false, bool rearm=false)
    {
        if (pressureFault) return BarrierState.FiredAndDogged;
        return state switch
        {
            BarrierState.HeldOpen when releaseCatch => BarrierState.SoftClosed,
            BarrierState.FiredAndDogged when equalized && inspect => BarrierState.Inspected,
            BarrierState.Inspected when !equalized => BarrierState.FiredAndDogged,
            BarrierState.Inspected when rearm => BarrierState.HeldOpen,
            BarrierState.SoftClosed when equalized && rearm => BarrierState.HeldOpen,
            _ => state
        };
    }
}
