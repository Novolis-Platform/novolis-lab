namespace PressureTubeRig;

internal sealed record AirlockFinding(
    string Id,
    string Closure,
    string Title,
    bool Ok,
    string Detail);
