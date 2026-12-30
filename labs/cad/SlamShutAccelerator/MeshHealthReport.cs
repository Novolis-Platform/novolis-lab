namespace SlamShutAccelerator;

internal sealed record MeshHealthReport(
    string Name,
    int Triangles,
    int BoundaryEdges,
    int Degenerate,
    float VolumeM3,
    bool Closed,
    bool Ok,
    string Detail);
