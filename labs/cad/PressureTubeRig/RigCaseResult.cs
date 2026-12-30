namespace PressureTubeRig;

internal sealed record RigCaseResult(
    string Id,
    string Title,
    bool Ok,
    string Detail,
    string Verdict = "")
{
    public string Label => string.IsNullOrWhiteSpace(Verdict) ? (Ok ? "pass" : "fail") : Verdict;
}
