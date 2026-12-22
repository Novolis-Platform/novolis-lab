namespace CalypsoCad.Session;

// Bit 0 = D1, bit 1 = D2, bit 2 = D3. Zero disallows all opening commands.
// Requests apply after closed confirmation from all three leaves.
internal static class AccessInterlock
{
    public static int Command(int request, bool docked, bool seal, bool equalized, bool power,
        bool closedConfirmed, bool crewPressure, bool pumpedDown, bool peerConfirmed, bool manual = false, bool authorized = false)
    {
        if ((!power && !manual) || !closedConfirmed) return 0;
        return request switch
        {
            1 when authorized && crewPressure && equalized => 1,
            2 when crewPressure && !pumpedDown && equalized => 2,
            4 when docked && seal && equalized && peerConfirmed => 4,
            4 when !docked && pumpedDown && equalized => 4,
            _ => 0
        };
    }

    // An open leaf must close and be proved closed before another request.
    // Loss of control power inhibits new motion, never implies a sealed chamber.
    public static bool CanCyclePressure(int openMask, bool closedConfirmed, bool power) =>
        power && closedConfirmed && openMask == 0;

    // Warning outputs stay asserted throughout a trip, including a fault hold.
    // Each mask requires feedback from the hold and both mezzanines.
    internal enum Phase { Idle, Warn, Bed, Grating, Hold, Arrived }
    internal readonly record struct CommandState(int AmberMask, bool Sound, bool Bed, bool Grating);
    public static CommandState GoodsCycle(Phase phase, int beaconFeedback, int audibleCompleted,
        bool sensorsHealthy, bool swingClear, bool aboveClear, bool belowClear,
        bool restrained, bool rider, bool power, bool otherDriveLocked, bool stoppedAndLocked)
    {
        if ((phase is Phase.Idle or Phase.Arrived) && stoppedAndLocked)
            return default;
        bool run = beaconFeedback == 7 && audibleCompleted == 7 && sensorsHealthy && otherDriveLocked &&
            FlatGoodsTravel(swingClear && aboveClear && belowClear, restrained, rider, power);
        return new(7, phase == Phase.Warn, run && phase == Phase.Bed, run && phase == Phase.Grating);
    }

    public static bool FlatGoodsTravel(bool clear, bool restrained, bool personPresent, bool power) =>
        clear && restrained && !personPresent && power;

    public static bool GoodsTravel(int closedGateMask, bool restrained, bool personPresent, bool power) =>
        closedGateMask == 7 && restrained && !personPresent && power;

    // The differential latch is in series with both drives.
    public static bool CanReleaseStern(bool equalized, bool isolated, bool stowed, bool power, bool handDrive) =>
        equalized && isolated && stowed && (power || handDrive);

    public static bool CanPressurizeHold(bool seated, bool locked, bool leakTestPassed,
        bool apronStowed, bool power) => seated && locked && leakTestPassed && apronStowed && power;
}
