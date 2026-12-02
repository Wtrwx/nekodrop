// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace NekoDrop.SingBoxCompat;

sealed class CoreCheckException(string message) : IOException(message);

static class Program
{
    internal static async Task<int> Main(string[] args)
    {
        if (args is ["--selftest"]) return await ConfigSelfTest.Run();
        if (args.Length < 2 || args[0].StartsWith("--", StringComparison.Ordinal)) return Usage();
        string? core = null;
        bool reset = false;
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--reset-bindings") reset = true;
            else if (args[i] == "--check" && i + 1 < args.Length) core = args[++i];
            else return Usage();
        }
        try
        {
            var prepared = await PrepareFile(args[0], args[1], reset, core);
            Console.WriteLine($"Created: {Path.GetFullPath(args[1])}");
            foreach (var change in prepared.Changes) Console.WriteLine("  " + change);
            foreach (var warning in prepared.Warnings) Console.WriteLine("WARNING: " + warning);
            Console.WriteLine("Load this copy in sing-box and restart the core. Keep the original configuration to roll back.");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
                                      InvalidOperationException or ArgumentException or Win32Exception)
        {
            // Do not echo source JSON or core output: it can contain credentials.
            Console.Error.WriteLine($"Could not create a coexistence configuration ({ex.GetType().Name}).");
            if (ex is InvalidDataException or CoreCheckException) Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("Check input/output paths, use a new output filename, and validate the source with your sing-box core.");
            return 1;
        }
    }

    internal static async Task<PreparedConfig> PrepareFile(string input, string output, bool reset = false, string? core = null)
    {
        input = Path.GetFullPath(input);
        output = Path.GetFullPath(output);
        if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase) || File.Exists(output) || Directory.Exists(output))
            throw new IOException("The output must be a new file, separate from the original configuration.");
        var prepared = SingBoxConfig.Prepare(await File.ReadAllTextAsync(input), reset);
        string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                await writer.WriteAsync(prepared.Json);
            if (core is not null) await CheckCore(core, temporary);
            File.Move(temporary, output); // No overwrite, including when another process creates output during the check.
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return prepared;
    }

    static async Task CheckCore(string core, string configuration)
    {
        var start = new ProcessStartInfo(Path.GetFullPath(core))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (string argument in new[] { "check", "-c", configuration }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Could not start the sing-box core.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(deadline.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw new CoreCheckException("sing-box check timed out.");
        }
        await Task.WhenAll(stdout, stderr);
        if (process.ExitCode != 0) throw new CoreCheckException("The sing-box core rejected the generated configuration. To inspect its diagnostic locally, generate without --check, then run sing-box check -c on that copy.");
    }

    static int Usage()
    {
        Console.WriteLine("nekodrop-singbox-compat <input.json> <new-output.json> [--check <sing-box.exe>] [--reset-bindings]");
        Console.WriteLine("Prepares a separate Windows TUN configuration for sing-box 1.12+ / reF1nd; never overwrites existing files.");
        Console.WriteLine("--reset-bindings also clears explicit outbound, endpoint and DNS dialer interface/source-address bindings.");
        return 2;
    }
}
