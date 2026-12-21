namespace MacroPadLab;

internal sealed class MacroPadLabAgentView
{
    public required bool Connected { get; init; }
    public required bool Loaded { get; init; }
    public required string Status { get; init; }
    public required int SelectedSlot { get; init; }
    public required bool Pending { get; init; }
    public required long Revision { get; init; }
    public required string Lighting { get; init; }
    public required string LedMap { get; init; }
    public required int MacroCount { get; init; }
    public required string[] Actions { get; init; }
    public required string EverydayMatch { get; init; }
    public required string LastActivity { get; init; }
}
