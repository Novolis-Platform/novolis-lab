using Novolis.Avalonia.Agent.Protocol;
using Novolis.Transports.LocalIpc;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: FourDShot screenshot <png> <endpoint>");
    Console.Error.WriteLine("       FourDShot tree <endpoint>");
    Console.Error.WriteLine("       FourDShot click <endpoint> <text-or-id>");
    Console.Error.WriteLine("       FourDShot select <endpoint> <controlId> <itemText>");
    Console.Error.WriteLine("       FourDShot type <endpoint> <controlId> <text>");
    Console.Error.WriteLine("       FourDShot keys <endpoint> <controlId> <key>");
    return 2;
}

var mode = args[0];
if (mode == "screenshot")
{
    if (args.Length < 3)
        return 2;
    return await Screenshot(args[1], args[2]);
}

if (mode == "tree")
{
    await using var client = await Connect(args[1]);
    var tree = await client.TreeAsync(interactiveOnly: false);
    if (!tree.Success)
        throw new InvalidOperationException(tree.Error ?? "tree failed");
    foreach (var node in tree.Nodes)
        Console.WriteLine($"{node.Id}\t{node.Role}\t{node.Text}\t{node.Path}");
    return 0;
}

if (mode == "click")
{
    if (args.Length < 3)
        return 2;
    await using var client = await Connect(args[1]);
    var tree = await client.TreeAsync(interactiveOnly: false);
    var target = tree.Nodes.FirstOrDefault(node =>
        string.Equals(node.Id, args[2], StringComparison.OrdinalIgnoreCase)
        || string.Equals(node.Text, args[2], StringComparison.OrdinalIgnoreCase)
        || (node.Text?.Contains(args[2], StringComparison.OrdinalIgnoreCase) ?? false));
    if (target is null)
        throw new InvalidOperationException($"No UI node matching '{args[2]}'.");
    var click = await client.ClickAsync(controlId: target.Id);
    if (!click.Success)
        throw new InvalidOperationException(click.Error ?? "click failed");
    Console.WriteLine($"CLICKED {target.Id} {target.Text}");
    return 0;
}

if (mode == "type")
{
    if (args.Length < 4)
        return 2;
    await using var client = await Connect(args[1]);
    var typed = await client.TypeAsync(args[2], args[3], clear: true);
    if (!typed.Success)
        throw new InvalidOperationException(typed.Error ?? "type failed");
    Console.WriteLine($"TYPED {args[2]} {args[3]}");
    return 0;
}

if (mode == "keys")
{
    if (args.Length < 4)
        return 2;
    await using var client = await Connect(args[1]);
    var typed = await client.TypeAsync(args[2], text: null, keys: [args[3]], clear: false);
    if (!typed.Success)
        throw new InvalidOperationException(typed.Error ?? "keys failed");
    Console.WriteLine($"KEYS {args[2]} {args[3]}");
    return 0;
}

if (mode == "select")
{
    if (args.Length < 4)
        return 2;
    await using var client = await Connect(args[1]);
    var select = await client.SelectAsync(args[2], itemText: args[3]);
    if (!select.Success)
        throw new InvalidOperationException(select.Error ?? "select failed");
    Console.WriteLine($"SELECTED {args[2]} {args[3]}");
    return 0;
}

Console.Error.WriteLine($"Unknown mode {mode}");
return 2;

static async Task<UiAgentClient> Connect(string endpointAddress)
{
    var endpoint = new LocalIpcEndpoint(endpointAddress, LocalIpcTransportKind.NamedPipe);
    var client = new UiAgentClient();
    await client.ConnectAsync(endpoint);
    var hello = await client.HelloAsync();
    if (!hello.Success)
        throw new InvalidOperationException(hello.Error ?? "UI agent hello failed.");
    return client;
}

static async Task<int> Screenshot(string pngPath, string endpointAddress)
{
    await using var client = await Connect(endpointAddress);
    var shot = await client.ScreenshotAsync(maxWidth: 1600);
    if (!shot.Success || shot.Png is null || shot.Png.Length < 32)
        throw new InvalidOperationException(shot.Error ?? "screenshot failed");
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pngPath))!);
    await File.WriteAllBytesAsync(pngPath, shot.Png);
    Console.WriteLine($"WROTE {pngPath} {shot.Width}x{shot.Height}");
    return 0;
}
