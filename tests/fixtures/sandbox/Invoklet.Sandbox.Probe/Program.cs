using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using Invoklet.Sandbox.Probe;

try
{
    return await RunAsync(args);
}
catch (Exception exception) when (IsDenial(exception))
{
    Console.WriteLine($"{ProbeProtocol.Denied} {exception.GetType().Name}: {exception.Message}");
    return ProbeProtocol.DeniedExitCode;
}
catch (Exception exception)
{
    Console.WriteLine($"{ProbeProtocol.Error} {exception.GetType().Name}: {exception.Message}");
    return ProbeProtocol.ErrorExitCode;
}

static async Task<int> RunAsync(string[] args)
{
    if (args.Length == 0)
        throw new ArgumentException("No command; give read, write, exec, connect, alloc, spawn, wait, getenv or cwd.");
    switch (args[0], args.Length)
    {
        case (ProbeProtocol.Read, 2):
            _ = await File.ReadAllBytesAsync(args[1]);
            break;
        case (ProbeProtocol.Write, 2):
            await File.WriteAllTextAsync(args[1], "written by the sandbox probe");
            break;
        case (ProbeProtocol.Exec, >= 2):
            await ExecAsync(args[1], args[2..]);
            break;
        case (ProbeProtocol.Connect, 3):
            using (var client = new TcpClient())
                await client.ConnectAsync(args[1], int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
            break;
        case (ProbeProtocol.Alloc, 2):
            Alloc(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            break;
        case (ProbeProtocol.Spawn, 2):
            await SpawnAsync(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            break;
        case (ProbeProtocol.Wait, 1):
            await Console.In.ReadToEndAsync();
            break;
        case (ProbeProtocol.GetEnv, 2):
            Console.WriteLine(Environment.GetEnvironmentVariable(args[1]) ?? ProbeProtocol.Unset);
            break;
        case (ProbeProtocol.Cwd, 1):
            Console.WriteLine(Environment.CurrentDirectory);
            break;
        default:
            throw new ArgumentException($"Unknown command or wrong number of arguments: {string.Join(' ', args)}");
    }
    Console.WriteLine(ProbeProtocol.Ok);
    return 0;
}

static async Task ExecAsync(string program, string[] arguments)
{
    var startInfo = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true };
    foreach (var argument in arguments)
        startInfo.ArgumentList.Add(argument);
    using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"{program} did not start.");
    await process.StandardOutput.ReadToEndAsync();
    await process.WaitForExitAsync();
    if (process.ExitCode != 0)
        throw new InvalidOperationException($"{program} exited with {process.ExitCode}.");
}

static void Alloc(int megabytes)
{
    const int Chunk = 1024 * 1024;
    var blocks = new List<byte[]>(megabytes);
    for (int i = 0; i < megabytes; i++)
    {
        var block = GC.AllocateUninitializedArray<byte>(Chunk);
        // Touch every page, so the memory is committed and not only reserved.
        for (int offset = 0; offset < Chunk; offset += 4096)
            block[offset] = 1;
        blocks.Add(block);
    }
    GC.KeepAlive(blocks);
}

static async Task SpawnAsync(int count)
{
    var self = Environment.ProcessPath ?? throw new InvalidOperationException("The probe's own path is unknown.");
    var host = Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
    var children = new List<Process>();
    try
    {
        for (int i = 0; i < count; i++)
        {
            var startInfo = new ProcessStartInfo(self) { UseShellExecute = false, RedirectStandardInput = true };
            if (host)
                startInfo.ArgumentList.Add(typeof(ProbeProtocol).Assembly.Location);
            startInfo.ArgumentList.Add(ProbeProtocol.Wait);
            children.Add(Process.Start(startInfo) ?? throw new InvalidOperationException("A copy did not start."));
        }
    }
    finally
    {
        foreach (var child in children)
        {
            child.StandardInput.Close();
            await child.WaitForExitAsync();
            child.Dispose();
        }
    }
}

// What the operating system says when a sandbox refuses: access denied, operation not permitted, or a socket error of
// the same kind. Out of memory counts too, since a limit is how a sandbox refuses memory.
static bool IsDenial(Exception exception) => exception switch
{
    UnauthorizedAccessException or OutOfMemoryException => true,
    SocketException socket => socket.SocketErrorCode is SocketError.AccessDenied or SocketError.NetworkUnreachable,
    Win32Exception win32 => win32.NativeErrorCode is 1 or 5 or 13, // EPERM, ERROR_ACCESS_DENIED, EACCES
    IOException io => (io.HResult & 0xFFFF) is 1 or 5 or 13,
    _ => exception.InnerException is { } inner && IsDenial(inner),
};
