using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace GameAtlas.Core.Services;

/// <summary>
/// #465: Lossless Scaling is no longer part of Game Atlas, but a device that was set up still has the hidden start task, which
/// runs with administrator rights. This finds it and, when the player agrees, removes it. Lossless Scaling's own settings
/// and profiles aren't touched.
/// </summary>
public static class LsStartTask
{
    public const string Name = @"\GameAtlas\LosslessScaling";
    /// <summary>After this many times it's only a row in Settings › System.</summary>
    public const int AskAtMost = 3;

    public const string Title = "Remove the Lossless Scaling start task?";
    public const string Text = "Lossless Scaling is no longer part of Game Atlas. Remove its start task? Windows asks for permission.\n\n" +
        "Lossless Scaling's settings aren't changed. Profiles Game Atlas added stay there, and can still scale a game when you open Lossless Scaling.";

    public enum State { Unknown, Found, Gone }

    public static bool ShouldAsk(State state, int asked) => state == State.Found && asked < AskAtMost;

    /// <summary>What <c>schtasks /Query</c> said. Only a clear "it isn't there" counts as gone; a query that failed is asked again next time.</summary>
    public static State Read(int exitCode, string output, string error) =>
        exitCode == 0 && output.Contains("LosslessScaling", StringComparison.OrdinalIgnoreCase) ? State.Found
        : exitCode != 0 && error.Contains("cannot find", StringComparison.OrdinalIgnoreCase) ? State.Gone : State.Unknown;

    public static async Task<State> FindAsync()
    {
        if (!OperatingSystem.IsWindows()) return State.Unknown;
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{Name}\" /FO CSV /NH")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            });
            if (p is null) return State.Unknown;
            var (output, error) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
            await p.WaitForExitAsync();
            return Read(p.ExitCode, await output, await error);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException) { return State.Unknown; }
    }

    /// <summary>Deletes the task and its \GameAtlas folder. Windows asks for permission. False when that's refused or the task is still there.</summary>
    public static async Task<bool> RemoveAsync()
    {
        const string script =
            "$s=New-Object -ComObject Schedule.Service;$s.Connect();" +
            "$f=$s.GetFolder('\\GameAtlas');$f.DeleteTask('LosslessScaling',0);try{$s.GetFolder('\\').DeleteFolder('GameAtlas',0)}catch{}";
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -WindowStyle Hidden -Command \"{script}\"")
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            if (p is null) return false;
            await p.WaitForExitAsync();
            return p.ExitCode == 0 && await FindAsync() != State.Found;
        }
        catch (Win32Exception) { return false; } // the permission prompt was declined
    }
}
