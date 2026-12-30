namespace SlamShutAccelerator;

internal sealed record MeshSnapshot(
    Guid Id,
    string Kind,
    List<float[]>? MeshVertices,
    List<int>? MeshIndices,
    float[]? Center,
    float[]? HalfExtents,
    float[]? Color);
