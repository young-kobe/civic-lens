using System.Diagnostics;
using CivicLens.Tests.Fixtures;

namespace CivicLens.Tests.Host;

public sealed class OperatorCommandTests
{
    [Theory]
    [InlineData("1", null, 0)]
    [InlineData("9999", "2:vote:abc", 1)]
    [InlineData("1", "", 2)]
    public async Task TallyVerificationForwardsTheBoundedCountAndOptionalCursorAndPreservesTheExitCode(string count, string? cursor, int exitCode)
    {
        var arguments = cursor is null ? new[] { "releases", "tallies", "verify", count } : ["releases", "tallies", "verify", count, cursor];

        var result = await RunAsync(arguments, exitCode);

        Assert.Equal(exitCode, result.ExitCode);
        Assert.Equal(new[] { "run", "--rm", "cli" }.Concat(arguments), result.ComposeArguments);
    }

    [Theory]
    [InlineData("500", null)]
    [InlineData("500", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public async Task TheVoteTextBackfillForwardsTheBoundedCountAndOptionalCursor(string count, string? cursor)
    {
        var arguments = cursor is null ? new[] { "votes", "text", "backfill", count } : ["votes", "text", "backfill", count, cursor];

        var result = await RunAsync(arguments, 0);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(new[] { "run", "--rm", "cli" }.Concat(arguments), result.ComposeArguments);
    }

    [Theory]
    [InlineData("500", null)]
    [InlineData("500", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public async Task TheActionTextBackfillForwardsTheBoundedCountAndOptionalCursor(string count, string? cursor)
    {
        var arguments = cursor is null ? new[] { "actions", "text", "backfill", count } : ["actions", "text", "backfill", count, cursor];

        var result = await RunAsync(arguments, 0);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(new[] { "run", "--rm", "cli" }.Concat(arguments), result.ComposeArguments);
    }

    [Theory]
    [InlineData("100", null)]
    [InlineData("25", "bill-stream/congress-bills/bill/119/hr/1943/2025-01-01")]
    [InlineData("25", "bill-stream/$(touch cursor-executed)/bill/119/hr/1943/2025-01-01")]
    public async Task TheBillActionsBackfillForwardsTheBoundedCountAndOptionalCursor(string count, string? cursor)
    {
        var arguments = cursor is null ? new[] { "bills", "actions", "backfill", count } : ["bills", "actions", "backfill", count, cursor];

        var result = await RunAsync(arguments, 0);

        Assert.Equal(0, result.ExitCode);
        Assert.False(result.CursorExecuted);
        Assert.Equal(new[] { "run", "--rm", "cli" }.Concat(arguments), result.ComposeArguments);
    }

    [Theory]
    [InlineData("backfill", "100", null)]
    [InlineData("backfill", "100", "opaque-cursor; $(touch cursor-executed)")]
    [InlineData("verify", "100", null)]
    [InlineData("verify", "100", "opaque-cursor; $(touch cursor-executed)")]
    public async Task TheBillCountCommandsForwardTheBoundedCountAndOptionalCursor(string verb, string count, string? cursor)
    {
        var arguments = cursor is null ? new[] { "releases", "counts", verb, count } : ["releases", "counts", verb, count, cursor];

        var result = await RunAsync(arguments, 0);

        Assert.Equal(0, result.ExitCode);
        Assert.False(result.CursorExecuted);
        Assert.Equal(new[] { "run", "--rm", "cli" }.Concat(arguments), result.ComposeArguments);
    }

    [Theory]
    [InlineData("releases", "counts", "backfill")]
    [InlineData("releases", "counts", "backfill", "0")]
    [InlineData("releases", "counts", "verify", "10000")]
    [InlineData("releases", "counts", "verify", "1", "cursor", "extra")]
    [InlineData("releases", "counts", "verify 1", "2")]
    public async Task InvalidBillCountArgumentsNeverInvokeCompose(params string[] arguments)
    {
        var result = await RunAsync(arguments, 0);

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.ComposeArguments);
    }

    [Fact]
    public async Task TheRetiredReleasePruneForwardsTheBoundedCount()
    {
        string[] arguments = ["releases", "retired", "prune", "5"];

        var result = await RunAsync(arguments, 0);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(new[] { "run", "--rm", "cli" }.Concat(arguments), result.ComposeArguments);
    }

    [Theory]
    [InlineData("releases", "retired", "prune")]
    [InlineData("releases", "retired", "prune", "0")]
    [InlineData("releases", "retired", "prune", "10000")]
    [InlineData("releases", "retired", "prune", "1", "2")]
    public async Task InvalidRetiredReleasePruneArgumentsNeverInvokeCompose(params string[] arguments)
    {
        var result = await RunAsync(arguments, 0);

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.ComposeArguments);
    }

    // Backfills run with the worker stopped; these commands must never stop or start another service.
    [Theory]
    [InlineData("stop", new[] { "stop", "worker" })]
    [InlineData("start", new[] { "up", "--detach", "worker" })]
    public async Task TheWorkerCommandsChangeOnlyTheWorkerService(string verb, string[] composeArguments)
    {
        var result = await RunAsync(["worker", verb], 0, imagesMatchCheckout: true);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(composeArguments, result.ComposeArguments);
    }

    // A deploy that fails after its migration leaves the old image tag; an old worker would publish against the new schema.
    [Fact]
    public async Task TheWorkerDoesNotStartOnImagesOfAnotherCommit()
    {
        var result = await RunAsync(["worker", "start"], 0, imagesMatchCheckout: false);

        Assert.Equal(1, result.ExitCode);
        Assert.Empty(result.ComposeArguments);
    }

    [Theory]
    [InlineData(new[] { "releases", "columns", "backfill" }, new[] { "run", "--rm", "cli", "releases", "columns", "backfill" })]
    [InlineData(new[] { "check", "live" }, new[] { "check-live" })]
    public async Task TheFixedCommandsRunTheirOwnScript(string[] arguments, string[] forwarded)
    {
        var result = await RunAsync(arguments, 0);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(forwarded, result.ComposeArguments);
    }

    [Theory]
    [InlineData("worker", "stop", "review")]
    [InlineData("worker", "start", "--build")]
    [InlineData("backup", "now")]
    [InlineData("backup", "status", "now")]
    [InlineData("check", "live", "now")]
    [InlineData("releases", "columns", "backfill", "1")]
    public async Task ExtraWorkerAndBackupArgumentsAreRefused(params string[] arguments)
    {
        var result = await RunAsync(arguments, 0);

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.ComposeArguments);
    }

    [Theory]
    [InlineData("votes", "text", "backfill")]
    [InlineData("votes", "text", "backfill", "0")]
    [InlineData("votes", "text", "backfill", "1", "a", "extra")]
    public async Task InvalidVoteTextBackfillArgumentsNeverInvokeCompose(params string[] arguments)
    {
        var result = await RunAsync(arguments, 0);

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.ComposeArguments);
    }

    [Theory]
    [InlineData("actions", "text", "backfill")]
    [InlineData("actions", "text", "backfill", "0")]
    [InlineData("actions", "text", "backfill", "1", "a", "extra")]
    public async Task InvalidActionTextBackfillArgumentsNeverInvokeCompose(params string[] arguments)
    {
        var result = await RunAsync(arguments, 0);

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.ComposeArguments);
    }

    [Theory]
    [InlineData("bills", "actions", "backfill")]
    [InlineData("bills", "actions", "backfill", "0")]
    [InlineData("bills", "actions", "backfill", "1", "cursor", "extra")]
    public async Task InvalidBillActionsBackfillArgumentsNeverInvokeCompose(params string[] arguments)
    {
        var result = await RunAsync(arguments, 0);

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.ComposeArguments);
    }

    [Theory]
    [InlineData("releases", "tallies", "verify")]
    [InlineData("releases", "tallies", "verify", "0")]
    [InlineData("releases", "tallies", "verify", "01")]
    [InlineData("releases", "tallies", "verify", "10000")]
    [InlineData("releases", "tallies", "verify", "1", "1:a", "extra")]
    [InlineData("releases", "tallies", "verify 1", "2")]
    public async Task InvalidTallyArgumentsNeverInvokeCompose(params string[] arguments)
    {
        var result = await RunAsync(arguments, 0);

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.ComposeArguments);
    }

    [Fact]
    public async Task CursorShellSyntaxIsForwardedLiterallyAndNeverExecuted()
    {
        var result = await RunAsync(["releases", "tallies", "verify", "1", "2:vote:abc; $(touch cursor-executed)"], 0);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("2:vote:abc; $(touch cursor-executed)", result.ComposeArguments[^1]);
        Assert.False(result.CursorExecuted);
    }

    private static async Task<CommandResult> RunAsync(string[] arguments, int exitCode, bool? imagesMatchCheckout = null)
    {
        var folder = Directory.CreateTempSubdirectory("operator-command-").FullName;
        try
        {
            var script = await File.ReadAllTextAsync(Path.Combine(RepositoryRoot.FullName, "deploy", "scripts", "operator-command.sh"));
            Assert.Contains("lock_file=/run/civic-lens-ops.lock", script, StringComparison.Ordinal);
            Assert.Contains("repository=/opt/civic-lens", script, StringComparison.Ordinal);
            Assert.Contains("image_tag_file=/srv/civic-lens/env/compose.env", script, StringComparison.Ordinal);
            script = script.Replace("lock_file=/run/civic-lens-ops.lock", "lock_file=" + Quote(Path.Combine(folder, "ops.lock")), StringComparison.Ordinal)
                .Replace("repository=/opt/civic-lens", "repository=" + Quote(folder), StringComparison.Ordinal)
                .Replace("image_tag_file=/srv/civic-lens/env/compose.env", "image_tag_file=" + Quote(Path.Combine(folder, "compose.env")), StringComparison.Ordinal);
            var wrapper = Path.Combine(folder, "operator-command.sh");
            await File.WriteAllTextAsync(wrapper, script);
            var compose = Path.Combine(folder, "deploy", "scripts", "compose.sh");
            Directory.CreateDirectory(Path.GetDirectoryName(compose)!);
            await File.WriteAllTextAsync(compose, """
                #!/usr/bin/env bash
                printf '%s\0' "$@" > "$CIVIC_LENS_TEST_ARGS"
                exit "$CIVIC_LENS_TEST_EXIT"
                """);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(compose, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var checkLive = Path.Combine(folder, "deploy", "scripts", "check-live.sh");
            await File.WriteAllTextAsync(checkLive, """
                #!/usr/bin/env bash
                printf '%s\0' check-live > "$CIVIC_LENS_TEST_ARGS"
                """);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(checkLive, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if (imagesMatchCheckout is { } matches)
            {
                var checkout = await CommitCheckoutAsync(folder);
                await File.WriteAllTextAsync(Path.Combine(folder, "compose.env"), "CIVIC_LENS_IMAGE_TAG=" + (matches ? checkout : new string('0', 40)) + "\n");
            }
            var captured = Path.Combine(folder, "arguments");
            var start = new ProcessStartInfo("bash") { WorkingDirectory = folder, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(wrapper);
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            start.Environment["CIVIC_LENS_TEST_ARGS"] = captured;
            start.Environment["CIVIC_LENS_TEST_EXIT"] = exitCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await process.WaitForExitAsync(timeout.Token); }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }
            await Task.WhenAll(output, error);
            var forwarded = File.Exists(captured) ? (await File.ReadAllTextAsync(captured)).Split('\0')[..^1] : [];
            return new(process.ExitCode, forwarded, File.Exists(Path.Combine(folder, "cursor-executed")));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    // commit-tree makes the checkout commit without running any commit hook of the machine.
    private static async Task<string> CommitCheckoutAsync(string folder)
    {
        var start = new ProcessStartInfo("bash") { WorkingDirectory = folder, UseShellExecute = false, RedirectStandardOutput = true };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("set -e; git init -q; commit=$(git commit-tree \"$(git mktree </dev/null)\" -m checkout); git update-ref HEAD \"$commit\"; echo \"$commit\"");
        foreach (var name in new[] { "GIT_AUTHOR_NAME", "GIT_AUTHOR_EMAIL", "GIT_COMMITTER_NAME", "GIT_COMMITTER_EMAIL" }) start.Environment[name] = "test";
        using var process = Process.Start(start)!;
        var commit = (await process.StandardOutput.ReadToEndAsync()).Trim();
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        return commit;
    }

    private static string Quote(string value) => "'" + value.Replace("'", "'\"'\"'", StringComparison.Ordinal) + "'";

    private sealed record CommandResult(int ExitCode, string[] ComposeArguments, bool CursorExecuted);
}
