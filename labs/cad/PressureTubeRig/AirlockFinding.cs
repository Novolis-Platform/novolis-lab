namespace PressureTubeRig;

internal sealed record AirlockFinding(
    string Id,
    string Closure,
    string Title,
    bool Ok,
    string Detail,
    string Verdict = "")
{
    public string Label => string.IsNullOrWhiteSpace(Verdict) ? (Ok ? "pass" : "fail") : Verdict;
}
