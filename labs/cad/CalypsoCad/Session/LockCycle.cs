namespace CalypsoCad.Session;

// Quasi-static fictional cycle. Pressures are fractions of habitat pressure.
// Each step ends with the operator stopping the drive or isolating the valve.
// A trapped key excludes hatch travel during a pressure change.
internal readonly record struct LockCycle(double A, double B, int Open = 0,
    bool Venting = false, bool Tripped = false, int Spent = 0)
{
    private bool Isolated => Open == 0 && !Tripped && !Venting;

    public LockCycle Drive(int door, bool authorized = false, bool power = false,
        bool docked = false, bool seal = false, bool peer = false)
    {
        if (!Isolated || (door == 1 && !authorized)) return this;
        var equal = door switch
        {
            1 => A == 1,
            2 => A == B,
            4 => B == (docked ? 1 : 0),
            _ => false
        };
        int leaf = AccessInterlock.Command(door, docked, seal, equal, power, Isolated,
            A == 1, B == 0, peer, manual: !power, authorized: authorized);
        return this with { Open = leaf };
    }

    public LockCycle Secure() => this with { Open = 0 };
    public LockCycle VentOutside(bool docked) =>
        Isolated && !docked ? this with { Venting = true, B = 0 } : this;
    public LockCycle ShutVent() => this with { Venting = false };
    public LockCycle Pump(double target, bool power) =>
        Isolated && power && target is >= 0 and <= 1 ? this with { B = target } : this;
    public LockCycle Fault() => this with { Tripped = true, Open = 0, Venting = false };

    public LockCycle Balance(double room, double chamber)
    {
        if (!Isolated || !(room > 0 && chamber > 0)) return this;
        double common = (A * room + B * chamber) / (room + chamber);
        return this with { A = common, B = common };
    }

    public LockCycle Restore(int bottle, double usable, double total)
    {
        if (!Isolated || bottle is not (1 or 2) || (Spent & bottle) != 0 ||
            A != B || !(A >= 0 && A < 1 && total > 0 && usable >= (1 - A) * total)) return this;
        return this with { A = 1, B = 1, Spent = Spent | bottle };
    }
}
