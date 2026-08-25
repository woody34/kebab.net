using System.Diagnostics;

namespace Kebab.Api.Tests;

internal static class Docker
{
    public static bool Available()
    {
        try
        {
            var start = new ProcessStartInfo("docker", "info")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var process = Process.Start(start);
            if (process is null)
            {
                return false;
            }

            if (!process.WaitForExit(8000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                    // Best-effort abort of a hung docker CLI.
                }

                return false;
            }

            return process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

public sealed class DockerFactAttribute : SkippableFactAttribute
{
    public DockerFactAttribute()
    {
        if (!Docker.Available())
        {
            Skip = "Docker is not available.";
        }
    }
}
