using System.Numerics;
using SpaceflightHelm.View;

namespace SpaceflightHelm.Tests;

public sealed class CraftFrameTests
{
    [Test]
    public async Task Craft_up_maps_to_modeling_up()
    {
        var up = CraftFrame.ToModeling(Vector3.UnitZ);
        await Assert.That(up.Y).IsEqualTo(1);
        await Assert.That(up.X).IsEqualTo(0);
        await Assert.That(up.Z).IsEqualTo(0);
    }

    [Test]
    public async Task Craft_port_maps_to_modeling_negative_z()
    {
        var port = CraftFrame.ToModeling(Vector3.UnitY);
        await Assert.That(port.Z).IsEqualTo(-1);
    }
}
