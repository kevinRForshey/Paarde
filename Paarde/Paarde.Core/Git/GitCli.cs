using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Paarde.Core.Git;

public interface IGitCli
{
    Task<GitResult> RunAsync(string workingDirectoryPath, IReadOnlyList<string> arguments, string? standardInput = null,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default);
}

// Runs git with an ArgumentList (never a shell string), no terminal prompts, and a timeout.
public sealed class GitCli : IGitCli
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    public async Task<GitResult> RunAsync(string workingDirectoryPath, IReadOnlyList<string> arguments, string? standardInput = null,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        GitArgumentGuard.EnsureSafe(arguments);

        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = workingDirectoryPath,
            RedirectStandardInput = standardInput != null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        startInfo.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout ?? DefaultTimeout);

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            return GitResult.Failure($"git couldn't be started: {ex.Message}");
        }

        if (process is null)
        {
            return GitResult.Failure("git couldn't be started.");
        }

        using (process)
        {
            if (standardInput != null)
            {
                await process.StandardInput.WriteAsync(standardInput);
                process.StandardInput.Close();
            }

            var stdout = process.StandardOutput.ReadToEndAsync(timeoutSource.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeoutSource.Token);
            try
            {
                await process.WaitForExitAsync(timeoutSource.Token);
                return new GitResult(process.ExitCode, await stdout, await stderr);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                return GitResult.Failure($"git {arguments.FirstOrDefault()} timed out.");
            }
        }
    }
}

// NFR: the flow never runs a git command that can discard work or rewrite a remote.
public static class GitArgumentGuard
{
    private static readonly HashSet<string> ForbiddenSubcommands = new(StringComparer.Ordinal)
    {
        "reset", "clean", "checkout", "stash", "rebase", "filter-branch", "gc", "prune", "update-ref",
    };

    private static readonly HashSet<string> ForbiddenFlags = new(StringComparer.Ordinal)
    {
        "--force", "-f", "--force-with-lease", "--hard", "--mirror", "--delete", "-D", "--prune", "--worktree",
    };

    public static void EnsureSafe(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            throw new ArgumentException("No git subcommand given.", nameof(arguments));
        }

        if (ForbiddenSubcommands.Contains(arguments[0]))
        {
            throw new InvalidOperationException($"git {arguments[0]} isn't allowed from the guided flow.");
        }

        // `git rm` without --cached deletes the files from disk.
        if (arguments[0] == "rm" && !arguments.TakeWhile(a => a != "--").Contains("--cached"))
        {
            throw new InvalidOperationException("git rm is only allowed with --cached from the guided flow.");
        }

        // Flags after "--" are paths, so a file named "-f" is fine.
        foreach (var argument in arguments.TakeWhile(a => a != "--"))
        {
            if (ForbiddenFlags.Contains(argument) || argument.StartsWith('+'))
            {
                throw new InvalidOperationException($"git argument '{argument}' isn't allowed from the guided flow.");
            }
        }
    }
}
