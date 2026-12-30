namespace PressureTubeRig;

internal sealed record MeshHealthReport(
    string Name,
    int Triangles,
    int BoundaryEdges,
    int Degenerate,
    float MinEdgeM,
    float VolumeM3,
    float SizeX,
    float SizeY,
    float SizeZ,
    bool Closed,
    bool Ok,
    string Detail);
