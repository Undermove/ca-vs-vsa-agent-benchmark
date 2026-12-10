// CA vs VSA agent benchmark harness. A .NET file-based app:
//
//   dotnet run harness/bench.cs -- run --task T01 --runs 3
//   dotnet run harness/bench.cs -- report
//
// See README.md for every command and option.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

var cli = Cli.Parse(args);
var bench = Bench.Locate(cli.Get("root"));

try
{
    return cli.Command switch
    {
        "run" => await Commands.Run(bench, cli),
        "prepare" => await Commands.Prepare(bench, cli),
        "grade" => await Commands.Grade(bench, cli),
        "report" => Commands.Report(bench, cli),
        "stats" => Commands.Stats(bench),
        "analyze" => Commands.Analyze(cli),
        "probe" => await Commands.Probe(bench, cli),
        _ => Commands.Help()
    };
}
catch (BenchException ex)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 1;
}

// ------------------------------------------------------------------------------------------------
// Commands
// ------------------------------------------------------------------------------------------------

static class Commands
{
    public const string PromptFooter = """

        ---

        You are working in this repository on your own; nobody will answer questions.
        Implement the change described above. When you are done, the solution must build
        with no warnings or errors (`dotnet build RoomBookings.slnx`) and all tests must pass
        (`dotnet test RoomBookings.slnx`; Docker is running). Do not commit.
        """;

    // Read-only and build tooling the agent may run without prompting (default permission mode).
    public static readonly string[] AllowedTools =
    [
        "Read", "Edit", "Write", "MultiEdit", "Glob", "Grep", "LS", "TodoWrite", "Task",
        "Bash(dotnet:*)", "Bash(git:*)", "Bash(docker:*)", "Bash(ls:*)", "Bash(cat:*)", "Bash(head:*)",
        "Bash(tail:*)", "Bash(find:*)", "Bash(grep:*)", "Bash(rg:*)", "Bash(wc:*)", "Bash(sed:*)",
        "Bash(cd:*)", "Bash(pwd)", "Bash(echo:*)", "Bash(mkdir:*)", "Bash(sort:*)", "Bash(diff:*)",
        "PowerShell(dotnet:*)", "PowerShell(git:*)", "PowerShell(docker:*)", "PowerShell(Get-ChildItem:*)",
        "PowerShell(Get-Content:*)", "PowerShell(Select-String:*)", "PowerShell(ls:*)", "PowerShell(cat:*)"
    ];

    public static int Help()
    {
        Console.WriteLine("""
            CA vs VSA agent benchmark

            run      --task T01[,T02|all] [--arch ca,vsa] [--runs 3] [--model sonnet] [--effort high]
                     [--no-agents-md] [--parallel] [--yolo] [--timeout-min 30] [--label name]
                     [--work-dir path] [--keep-workspaces] [--dry-run]
            prepare  --arch ca|vsa [--task T01] --out <dir> [--no-agents-md]
            grade    --workspace <dir> --task T01 [--out <dir>]
            report   [--results <dir>] [--run <runId>]
            analyze  --transcript <transcript.jsonl> [--workspace <dir the agent ran in>]
            stats
            probe    [--arch vsa] [--model sonnet] [--no-agents-md]   (one short session: what instructions can the agent see?)
            """);
        return 0;
    }

    public static async Task<int> Run(Bench bench, Cli cli)
    {
        string[] tasks = bench.ResolveTasks(cli.Get("task") ?? throw new BenchException("--task is required"));
        string[] arches = (cli.Get("arch") ?? "ca,vsa").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int runs = int.Parse(cli.Get("runs") ?? "1", CultureInfo.InvariantCulture);
        var settings = new AgentSettings(
            Model: cli.Get("model") ?? "sonnet",
            Effort: cli.Get("effort"),
            AgentsMd: !cli.Has("no-agents-md"),
            Yolo: cli.Has("yolo"),
            Timeout: TimeSpan.FromMinutes(double.Parse(cli.Get("timeout-min") ?? "30", CultureInfo.InvariantCulture)),
            DryRun: cli.Has("dry-run"));

        string runId = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) +
                       (cli.Get("label") is { } label ? "-" + label : "");
        string workRoot = Path.GetFullPath(Path.Combine(cli.Get("work-dir") ?? Path.Combine(Path.GetTempPath(), "ca-vsa-bench"), runId));
        string resultsRoot = Path.Combine(bench.Results, runId);
        Directory.CreateDirectory(resultsRoot);

        Console.WriteLine($"Run {runId}: tasks={string.Join(',', tasks)} arches={string.Join(',', arches)} runs={runs} model={settings.Model}" +
                          $"{(settings.Effort is null ? "" : " effort=" + settings.Effort)} agentsMd={settings.AgentsMd}");
        Console.WriteLine($"  workspaces: {workRoot}");
        Console.WriteLine($"  results:    {resultsRoot}");

        await Proc.Run("docker", ["pull", "-q", "postgres:17"], bench.Root, quiet: true);

        foreach (string task in tasks)
        {
            for (int i = 1; i <= runs; i++)
            {
                // Alternate the order so neither architecture always runs first (API latency drifts).
                string[] order = i % 2 == 1 ? arches : [.. arches.Reverse()];

                IEnumerable<Func<Task>> jobs = order.Select(arch => (Func<Task>)(async () =>
                {
                    string name = $"{task}-{arch}-{i}";
                    string workspace = Path.Combine(workRoot, name, "workspace");
                    string resultDir = Path.Combine(resultsRoot, task, $"{arch}-{i}");
                    await RunOne(bench, task, arch, i, settings, workspace, resultDir, runId);

                    if (!cli.Has("keep-workspaces"))
                    {
                        Fs.TryDelete(Path.Combine(workRoot, name));
                    }
                }));

                if (cli.Has("parallel"))
                {
                    await Task.WhenAll(jobs.Select(job => job()));
                }
                else
                {
                    foreach (Func<Task> job in jobs)
                    {
                        await job();
                    }
                }
            }
        }

        Console.WriteLine();
        Report(bench, new Cli("report", new() { ["run"] = runId }));
        return 0;
    }

    private static async Task RunOne(
        Bench bench, string task, string arch, int run, AgentSettings settings,
        string workspace, string resultDir, string runId)
    {
        string tag = $"[{task} {arch} #{run}]";
        Directory.CreateDirectory(resultDir);

        Console.WriteLine($"{tag} preparing workspace");
        await Workspace.Prepare(bench, arch, workspace, settings.AgentsMd);

        string prompt = File.ReadAllText(bench.TaskFile(task)) + PromptFooter;
        File.WriteAllText(Path.Combine(resultDir, "prompt.md"), prompt);

        Console.WriteLine($"{tag} agent running ({settings.Model})");
        AgentRun agent = await Agent.Run(settings, workspace, prompt, resultDir);
        Console.WriteLine($"{tag} agent finished in {agent.WallSeconds:F0}s, exit {agent.ExitCode}{(agent.TimedOut ? " (timed out)" : "")}");

        Transcript transcript = Transcript.Parse(Path.Combine(resultDir, "transcript.jsonl"), workspace);
        if (transcript.Init is { } init)
        {
            File.WriteAllText(Path.Combine(resultDir, "init.json"), init.ToJsonString(Json.Indented));
        }

        MemoryAudit memory = MemoryAudit.CheckAndClean(workspace, resultDir);
        DiffStats diff = await Workspace.Diff(workspace, resultDir);

        Console.WriteLine($"{tag} grading");
        Grade grade = await Grader.Run(bench, workspace, task, resultDir);

        var result = new JsonObject
        {
            ["runId"] = runId,
            ["task"] = task,
            ["arch"] = arch,
            ["run"] = run,
            ["model"] = settings.Model,
            ["effort"] = settings.Effort,
            ["agentsMd"] = settings.AgentsMd,
            ["permissionMode"] = settings.Yolo ? "bypassPermissions" : "acceptEdits+allowlist",
            ["dryRun"] = settings.DryRun,
            ["startedAt"] = agent.StartedAt.ToString("o", CultureInfo.InvariantCulture),
            ["wallSeconds"] = Math.Round(agent.WallSeconds, 1),
            ["exitCode"] = agent.ExitCode,
            ["timedOut"] = agent.TimedOut,
            ["claude"] = transcript.ToJson(),
            ["diff"] = diff.ToJson(),
            ["grade"] = grade.ToJson(),
            ["memory"] = memory.ToJson()
        };

        File.WriteAllText(Path.Combine(resultDir, "result.json"), result.ToJsonString(Json.Indented));

        Console.WriteLine(
            $"{tag} {(grade.Correct ? "CORRECT" : "INCORRECT")}  baseline {grade.BaselinePassed}/{grade.BaselineTotal}  " +
            $"task {grade.TaskPassed}/{grade.TaskTotal}  ${transcript.CostUsd:F2}  {transcript.TotalTokens:N0} tokens  " +
            $"{transcript.NumTurns} turns");

        if (memory.Files.Count > 0)
        {
            Console.WriteLine($"{tag} WARNING: the session left {memory.Files.Count} file(s) in {memory.ProjectDir}; copied to claude-project/ and removed");
        }
    }

    // One cheap session in a prepared workspace with the benchmark's exact flags. It asks the agent to report
    // every instruction and memory it was given, so you can confirm nothing from your own setup leaks in.
    public static async Task<int> Probe(Bench bench, Cli cli)
    {
        string arch = cli.Get("arch") ?? "vsa";
        var settings = new AgentSettings(
            Model: cli.Get("model") ?? "sonnet", Effort: null, AgentsMd: !cli.Has("no-agents-md"),
            Yolo: false, Timeout: TimeSpan.FromMinutes(5), DryRun: false);

        string root = Path.Combine(Path.GetTempPath(), "ca-vsa-bench", "probe-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        string workspace = Path.Combine(root, "workspace");
        string resultDir = Path.Combine(root, "result");
        Directory.CreateDirectory(resultDir);

        await Workspace.Prepare(bench, arch, workspace, settings.AgentsMd);
        const string prompt = """
            Do not use any tools. List every source of instructions or memory in your context other than this message and
            the built-in Claude Code system prompt: each AGENTS.md, CLAUDE.md or rules file (with its path), any auto-memory or MEMORY.md
            content, any skills, plugins, hooks or MCP servers. For each, give its path and its first line verbatim.
            If there are none of a kind, say "none". Do not guess.
            """;
        await Agent.Run(settings, workspace, prompt, resultDir);

        Transcript t = Transcript.Parse(Path.Combine(resultDir, "transcript.jsonl"), workspace);
        MemoryAudit memory = MemoryAudit.CheckAndClean(workspace, resultDir);
        string answer = File.ReadLines(Path.Combine(resultDir, "transcript.jsonl"))
            .Select(l => { try { return JsonNode.Parse(l); } catch (JsonException) { return null; } })
            .Where(e => e?["type"]?.GetValue<string>() == "result")
            .Select(e => e?["result"]?.ToString())
            .LastOrDefault() ?? "(no result event; see transcript.jsonl)";

        Console.WriteLine($"model: {t.SessionModel}");
        Console.WriteLine($"tools: {string.Join(", ", t.Init?["tools"]?.AsArray().Select(x => x?.ToString()) ?? [])}");
        Console.WriteLine($"mcp servers: {t.Init?["mcp_servers"]?.AsArray().Count ?? 0}, skills: {t.Init?["skills"]?.AsArray().Count ?? 0}, plugins: {t.Init?["plugins"]?.AsArray().Count ?? 0}");
        Console.WriteLine($"project state left in ~/.claude/projects: {memory.Files.Count} file(s)");
        Console.WriteLine($"cost: ${t.CostUsd:F3}");
        Console.WriteLine();
        Console.WriteLine(answer);
        Console.WriteLine();
        Console.WriteLine($"(transcript: {resultDir})");
        Fs.TryDelete(workspace);
        return 0;
    }

    public static async Task<int> Prepare(Bench bench, Cli cli)
    {
        string arch = cli.Get("arch") ?? throw new BenchException("--arch is required");
        string output = Path.GetFullPath(cli.Get("out") ?? throw new BenchException("--out is required"));
        await Workspace.Prepare(bench, arch, output, agentsMd: !cli.Has("no-agents-md"));

        if (cli.Get("task") is { } task)
        {
            string prompt = File.ReadAllText(bench.TaskFile(bench.ResolveTasks(task)[0])) + PromptFooter;
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(output)!, $"PROMPT-{task}.md"), prompt);
            Console.WriteLine($"Prompt written next to the workspace: PROMPT-{task}.md");
        }

        Console.WriteLine($"Workspace ready: {output}");
        return 0;
    }

    public static async Task<int> Grade(Bench bench, Cli cli)
    {
        string workspace = Path.GetFullPath(cli.Get("workspace") ?? throw new BenchException("--workspace is required"));
        string task = bench.ResolveTasks(cli.Get("task") ?? throw new BenchException("--task is required"))[0];
        string output = Path.GetFullPath(cli.Get("out") ?? Path.Combine(Path.GetDirectoryName(workspace)!, "grade"));
        Directory.CreateDirectory(output);

        Grade grade = await Grader.Run(bench, workspace, task, output);
        Console.WriteLine(grade.ToJson().ToJsonString(Json.Indented));
        return grade.Correct ? 0 : 2;
    }

    public static int Report(Bench bench, Cli cli)
    {
        string resultsDir = cli.Get("results") ?? bench.Results;
        IEnumerable<string> files = Directory.Exists(resultsDir)
            ? Directory.EnumerateFiles(resultsDir, "result.json", SearchOption.AllDirectories)
            : [];

        List<RunRow> rows = [.. files
            .Select(f => RunRow.From(JsonNode.Parse(File.ReadAllText(f))!))
            .Where(r => cli.Get("run") is not { } runId || r.RunId == runId)
            .OrderBy(r => r.Task).ThenBy(r => r.Arch).ThenBy(r => r.Run)];

        if (rows.Count == 0)
        {
            Console.WriteLine("No results yet.");
            return 0;
        }

        string scope = cli.Get("run") ?? "all-runs";
        string markdown = ReportWriter.Markdown(rows, scope);
        string reportDir = cli.Get("run") is { } id ? Path.Combine(resultsDir, id) : resultsDir;
        File.WriteAllText(Path.Combine(reportDir, "report.md"), markdown);
        File.WriteAllText(Path.Combine(reportDir, "runs.csv"), ReportWriter.Csv(rows));

        Console.WriteLine(markdown);
        Console.WriteLine($"Written: {Path.Combine(reportDir, "report.md")} and runs.csv");
        return 0;
    }

    public static int Analyze(Cli cli)
    {
        string transcript = cli.Get("transcript") ?? throw new BenchException("--transcript is required");
        Transcript parsed = Transcript.Parse(transcript, cli.Get("workspace") ?? "");
        Console.WriteLine(parsed.ToJson().ToJsonString(Json.Indented));
        return 0;
    }

    public static int Stats(Bench bench)
    {
        Console.WriteLine("| App | Projects | C# files | Lines | Avg lines/file | ~Tokens (chars/4) | Folders with .cs |");
        Console.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: |");

        foreach (string arch in new[] { "ca", "vsa" })
        {
            string src = Path.Combine(bench.Apps, arch, "src");
            string[] cs = [.. Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
                .Where(f => !Fs.IsBuildOutput(f) && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))];
            int projects = Directory.EnumerateFiles(src, "*.csproj", SearchOption.AllDirectories).Count();
            int lines = cs.Sum(f => File.ReadAllLines(f).Length);
            long chars = cs.Sum(f => new FileInfo(f).Length);
            int folders = cs.Select(Path.GetDirectoryName).Distinct().Count();

            Console.WriteLine($"| {arch} | {projects} | {cs.Length} | {lines:N0} | {lines / (double)cs.Length:F0} | {chars / 4:N0} | {folders} |");
        }

        Console.WriteLine();
        Console.WriteLine("Migrations are excluded. Tokens are a rough chars/4 estimate of reading every source file once.");
        return 0;
    }
}

// ------------------------------------------------------------------------------------------------
// Workspace: a throwaway copy of one app + the visible (baseline) acceptance tests, in its own git repo
// ------------------------------------------------------------------------------------------------

static class Workspace
{
    public static async Task Prepare(Bench bench, string arch, string workspace, bool agentsMd)
    {
        string app = Path.Combine(bench.Apps, arch);
        if (!Directory.Exists(app))
        {
            throw new BenchException($"Unknown arch '{arch}' (expected a folder under apps/).");
        }

        if (Directory.Exists(workspace))
        {
            throw new BenchException($"Workspace already exists: {workspace}");
        }

        Fs.CopyDirectory(app, workspace);

        // Visible tests = the baseline acceptance suite. Task tests stay hidden until grading.
        Fs.CopyDirectory(bench.Acceptance, Path.Combine(workspace, "tests", "AcceptanceTests"), exclude: ["Tasks"]);

        string slnx = Path.Combine(workspace, "RoomBookings.slnx");
        File.WriteAllText(slnx, File.ReadAllText(slnx).Replace(
            "</Solution>",
            "  <Folder Name=\"/tests/\">\n    <Project Path=\"tests/AcceptanceTests/AcceptanceTests.csproj\" />\n  </Folder>\n</Solution>",
            StringComparison.Ordinal));

        if (!agentsMd)
        {
            // CLAUDE.md only points to AGENTS.md, so both have to go.
            File.Delete(Path.Combine(workspace, "AGENTS.md"));
            File.Delete(Path.Combine(workspace, "CLAUDE.md"));
        }

        // Warm up outside the timed window: tool restore, NuGet restore, first build.
        await Proc.Run("dotnet", ["tool", "restore"], workspace, quiet: true);
        ProcResult build = await Proc.Run("dotnet", ["build", "RoomBookings.slnx", "-nologo", "-v", "q"], workspace, quiet: true);
        if (build.ExitCode != 0)
        {
            throw new BenchException($"Baseline workspace does not build:\n{build.Output}");
        }

        // The prompt demands a warning-free build, so a warning in the starting state sends the agent on a
        // detour that has nothing to do with the task. Both apps must start clean, test project included.
        string[] warnings = [.. build.Output.Split('\n')
            .Where(l => l.Contains(": warning ", StringComparison.Ordinal))
            .Select(l => l.Trim())
            .Distinct()];
        if (warnings.Length > 0)
        {
            throw new BenchException(
                $"Baseline workspace for '{arch}' builds with {warnings.Length} warning(s); fix the app before benchmarking:\n" +
                string.Join('\n', warnings.Take(10)));
        }

        await Git(workspace, "init", "-q");
        await Git(workspace, "config", "user.name", "bench");
        await Git(workspace, "config", "user.email", "bench@localhost");
        await Git(workspace, "config", "core.autocrlf", "false");
        await Git(workspace, "add", "-A");
        await Git(workspace, "commit", "-q", "-m", "baseline");
    }

    public static async Task<DiffStats> Diff(string workspace, string resultDir)
    {
        await Git(workspace, "add", "-A");
        ProcResult numstat = await Proc.Run("git", ["diff", "--cached", "--numstat", "--ignore-cr-at-eol"], workspace, quiet: true);
        ProcResult patch = await Proc.Run("git", ["diff", "--cached"], workspace, quiet: true);
        File.WriteAllText(Path.Combine(resultDir, "changes.patch"), patch.Output);

        var stats = new DiffStats();
        foreach (string line in numstat.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Split('\t');
            if (parts.Length < 3)
            {
                continue;
            }

            int added = int.TryParse(parts[0], out int a) ? a : 0;
            int removed = int.TryParse(parts[1], out int r) ? r : 0;
            string path = parts[2].Trim();
            stats.Add(path, added, removed);
        }

        return stats;
    }

    private static async Task Git(string cwd, params string[] args)
    {
        ProcResult result = await Proc.Run("git", args, cwd, quiet: true);
        if (result.ExitCode != 0)
        {
            throw new BenchException($"git {string.Join(' ', args)} failed: {result.Output}");
        }
    }
}

sealed class DiffStats
{
    public int Files { get; private set; }
    public int Added { get; private set; }
    public int Removed { get; private set; }
    public int SourceFiles { get; private set; }
    public int SourceAdded { get; private set; }
    public int SourceRemoved { get; private set; }
    public int MigrationFiles { get; private set; }
    public int TestFiles { get; private set; }
    public List<string> Paths { get; } = [];

    public void Add(string path, int added, int removed)
    {
        Files++;
        Added += added;
        Removed += removed;
        Paths.Add(path);

        if (path.Contains("/Migrations/", StringComparison.Ordinal))
        {
            MigrationFiles++;
        }
        else if (path.StartsWith("tests/", StringComparison.Ordinal))
        {
            TestFiles++;
        }
        else
        {
            SourceFiles++;
            SourceAdded += added;
            SourceRemoved += removed;
        }
    }

    public JsonObject ToJson() => new()
    {
        ["files"] = Files,
        ["added"] = Added,
        ["removed"] = Removed,
        ["sourceFiles"] = SourceFiles,
        ["sourceAdded"] = SourceAdded,
        ["sourceRemoved"] = SourceRemoved,
        ["migrationFiles"] = MigrationFiles,
        ["testFiles"] = TestFiles,
        ["paths"] = new JsonArray([.. Paths.Select(p => (JsonNode)p)])
    };
}

// ------------------------------------------------------------------------------------------------
// Agent: headless Claude Code, isolated from the user's global config
// ------------------------------------------------------------------------------------------------

sealed record AgentSettings(string Model, string? Effort, bool AgentsMd, bool Yolo, TimeSpan Timeout, bool DryRun);

sealed record AgentRun(DateTimeOffset StartedAt, double WallSeconds, int ExitCode, bool TimedOut);

static class Agent
{
    // Auto memory off (the env var outranks any settings file), no prompt history written, no
    // telemetry or update checks during a timed run.
    public static readonly Dictionary<string, string?> Env = new()
    {
        ["CLAUDE_CODE_DISABLE_AUTO_MEMORY"] = "1",
        ["CLAUDE_CODE_SKIP_PROMPT_HISTORY"] = "1",
        ["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1",
        ["DISABLE_AUTOUPDATER"] = "1"
    };

    public static async Task<AgentRun> Run(AgentSettings settings, string workspace, string prompt, string resultDir)
    {
        string transcriptPath = Path.Combine(resultDir, "transcript.jsonl");

        List<string> args =
        [
            "-p",
            "--output-format", "stream-json",
            "--verbose",
            "--model", settings.Model,
            // Isolation: load only this workspace's project settings, so none of the user's settings, hooks,
            // plugins or permissions apply. --setting-sources is not documented to stop user-level CLAUDE.md
            // or auto memory, so auto memory is also switched off explicitly here and in Env; run `probe`
            // to check what a session can see.
            "--setting-sources", "project",
            "--settings", """{"autoMemoryEnabled":false}""",
            "--strict-mcp-config", "--mcp-config", """{"mcpServers":{}}""",
            "--disable-slash-commands",
            "--no-session-persistence",
            "--disallowedTools", "WebSearch", "WebFetch"
        ];

        if (settings.Effort is { } effort)
        {
            args.AddRange(["--effort", effort]);
        }

        if (settings.Yolo)
        {
            // The workspace is a disposable copy; this skips every permission check inside it.
            args.AddRange(["--permission-mode", "bypassPermissions"]);
        }
        else
        {
            args.AddRange(["--permission-mode", "acceptEdits", "--allowedTools"]);
            args.AddRange(Commands.AllowedTools);
        }

        File.WriteAllText(Path.Combine(resultDir, "agent-args.txt"), string.Join(Environment.NewLine, args));

        DateTimeOffset started = DateTimeOffset.Now;
        var stopwatch = Stopwatch.StartNew();

        if (settings.DryRun)
        {
            File.WriteAllText(transcriptPath, "");
            return new AgentRun(started, 0, 0, false);
        }

        await using var transcript = new StreamWriter(transcriptPath, append: false, Encoding.UTF8);
        ProcResult result = await Proc.Run(
            "claude", args, workspace,
            stdin: prompt,
            timeout: settings.Timeout,
            onStdout: line => { lock (transcript) { transcript.WriteLine(line); } },
            stderrFile: Path.Combine(resultDir, "stderr.txt"),
            env: Env);

        return new AgentRun(started, stopwatch.Elapsed.TotalSeconds, result.ExitCode, result.TimedOut);
    }
}

/// <summary>Everything we learn from the stream-json transcript.</summary>
sealed class Transcript
{
    public double CostUsd { get; private set; }
    public long DurationMs { get; private set; }
    public long DurationApiMs { get; private set; }
    public int NumTurns { get; private set; }
    public bool IsError { get; private set; }
    public string? Subtype { get; private set; }
    public string? SessionModel { get; private set; }
    public JsonObject? Init { get; private set; }
    public long InputTokens { get; private set; }
    public long OutputTokens { get; private set; }
    public long CacheReadTokens { get; private set; }
    public long CacheCreationTokens { get; private set; }
    public long TotalTokens => InputTokens + OutputTokens + CacheReadTokens + CacheCreationTokens;
    public long PeakContextTokens { get; private set; }
    public int AssistantMessages { get; private set; }
    public int PermissionDenials { get; private set; }
    public JsonObject? ModelUsage { get; private set; }
    public Dictionary<string, int> ToolCalls { get; } = [];
    public int SubagentToolCalls { get; private set; }
    public HashSet<string> FilesRead { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int ReadCalls { get; private set; }
    public int ShellReadCalls { get; private set; }
    public HashSet<string> FilesEdited { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int EditCalls { get; private set; }
    public int SearchCalls { get; private set; }
    public int ShellCalls { get; private set; }
    public int BuildCommands { get; private set; }
    public int TestCommands { get; private set; }
    public int MigrationCommands { get; private set; }

    public static Transcript Parse(string path, string workspace)
    {
        var t = new Transcript();
        if (!File.Exists(path))
        {
            return t;
        }

        HashSet<string> seenMessages = [];
        long resultInput = 0, resultOutput = 0, resultCacheRead = 0, resultCacheCreation = 0;

        foreach (string line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line) || line[0] != '{')
            {
                continue;
            }

            JsonNode? e;
            try
            {
                e = JsonNode.Parse(line);
            }
            catch (JsonException)
            {
                continue;
            }

            switch (e?["type"]?.GetValue<string>())
            {
                case "system" when e["subtype"]?.GetValue<string>() == "init":
                    // What the session started with: resolved model, tools, MCP servers, skills, plugins.
                    t.Init = e.DeepClone().AsObject();
                    t.SessionModel = e["model"]?.GetValue<string>();
                    break;

                case "assistant":
                    t.OnAssistant(e, seenMessages, workspace);
                    break;

                case "result":
                    t.CostUsd = e["total_cost_usd"]?.GetValue<double>() ?? 0;
                    t.DurationMs = e["duration_ms"]?.GetValue<long>() ?? 0;
                    t.DurationApiMs = e["duration_api_ms"]?.GetValue<long>() ?? 0;
                    t.NumTurns = e["num_turns"]?.GetValue<int>() ?? 0;
                    t.IsError = e["is_error"]?.GetValue<bool>() ?? false;
                    t.Subtype = e["subtype"]?.GetValue<string>();
                    t.PermissionDenials = e["permission_denials"]?.AsArray().Count ?? 0;
                    t.ModelUsage = e["modelUsage"]?.DeepClone().AsObject();
                    resultInput = Long(e["usage"]?["input_tokens"]);
                    resultOutput = Long(e["usage"]?["output_tokens"]);
                    resultCacheRead = Long(e["usage"]?["cache_read_input_tokens"]);
                    resultCacheCreation = Long(e["usage"]?["cache_creation_input_tokens"]);
                    break;
            }
        }

        // Prefer modelUsage: it covers every model the session used, subagents included.
        if (t.ModelUsage is { Count: > 0 } models)
        {
            foreach ((string _, JsonNode? m) in models)
            {
                t.InputTokens += Long(m?["inputTokens"]);
                t.OutputTokens += Long(m?["outputTokens"]);
                t.CacheReadTokens += Long(m?["cacheReadInputTokens"]);
                t.CacheCreationTokens += Long(m?["cacheCreationInputTokens"]);
            }
        }
        else
        {
            t.InputTokens = resultInput;
            t.OutputTokens = resultOutput;
            t.CacheReadTokens = resultCacheRead;
            t.CacheCreationTokens = resultCacheCreation;
        }

        return t;
    }

    private void OnAssistant(JsonNode e, HashSet<string> seenMessages, string workspace)
    {
        JsonNode? message = e["message"];
        bool subagent = e["parent_tool_use_id"] is JsonValue;
        string id = message?["id"]?.GetValue<string>() ?? Guid.NewGuid().ToString();

        // stream-json can emit one event per content block of the same message; count usage once.
        if (seenMessages.Add(id) && !subagent)
        {
            AssistantMessages++;
            JsonNode? usage = message?["usage"];
            long context = Long(usage?["input_tokens"]) + Long(usage?["cache_read_input_tokens"]) + Long(usage?["cache_creation_input_tokens"]);
            PeakContextTokens = Math.Max(PeakContextTokens, context);
        }

        if (message?["content"] is not JsonArray content)
        {
            return;
        }

        foreach (JsonNode? block in content)
        {
            if (block?["type"]?.GetValue<string>() != "tool_use")
            {
                continue;
            }

            string name = block["name"]?.GetValue<string>() ?? "?";
            JsonNode? input = block["input"];
            ToolCalls[name] = ToolCalls.GetValueOrDefault(name) + 1;
            if (subagent)
            {
                SubagentToolCalls++;
            }

            switch (name)
            {
                case "Read":
                    ReadCalls++;
                    FilesRead.Add(Relative(input?["file_path"]?.GetValue<string>(), workspace));
                    break;
                case "Edit" or "Write" or "MultiEdit" or "NotebookEdit":
                    EditCalls++;
                    FilesEdited.Add(Relative(input?["file_path"]?.GetValue<string>(), workspace));
                    break;
                case "Grep" or "Glob" or "LS":
                    SearchCalls++;
                    break;
                case "Bash" or "PowerShell":
                    ShellCalls++;
                    string command = input?["command"]?.GetValue<string>() ?? "";
                    if (command.Contains("dotnet build", StringComparison.OrdinalIgnoreCase)) BuildCommands++;
                    if (command.Contains("dotnet test", StringComparison.OrdinalIgnoreCase)) TestCommands++;
                    if (command.Contains("migrations add", StringComparison.OrdinalIgnoreCase)) MigrationCommands++;
                    List<string> shellReads = ShellReads.Files(command, workspace);
                    if (shellReads.Count > 0)
                    {
                        // `cat a.cs b.cs` or `tail -n +1 src/Domain/Bookings/*.cs`: navigation done through the shell.
                        ShellReadCalls++;
                        foreach (string file in shellReads)
                        {
                            FilesRead.Add(Relative(file, workspace));
                        }
                    }

                    break;
            }
        }
    }

    private static string Relative(string? path, string workspace)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "?";
        }

        string full = path.Replace('\\', '/');
        string root = workspace.Replace('\\', '/').TrimEnd('/') + "/";
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full[root.Length..] : full;
    }

    private static long Long(JsonNode? node) => node is JsonValue v && v.TryGetValue(out long l) ? l : 0;

    public JsonObject ToJson() => new()
    {
        ["costUsd"] = Math.Round(CostUsd, 4),
        ["durationMs"] = DurationMs,
        ["durationApiMs"] = DurationApiMs,
        ["toolTimeMs"] = Math.Max(0, DurationMs - DurationApiMs),
        ["numTurns"] = NumTurns,
        ["isError"] = IsError,
        ["subtype"] = Subtype,
        ["sessionModel"] = SessionModel,
        ["permissionDenials"] = PermissionDenials,
        ["tokens"] = new JsonObject
        {
            ["input"] = InputTokens,
            ["output"] = OutputTokens,
            ["cacheRead"] = CacheReadTokens,
            ["cacheCreation"] = CacheCreationTokens,
            ["total"] = TotalTokens,
            ["peakContext"] = PeakContextTokens
        },
        ["assistantMessages"] = AssistantMessages,
        ["tools"] = new JsonObject
        {
            ["calls"] = ToolCalls.Values.Sum(),
            ["byName"] = new JsonObject(ToolCalls.OrderByDescending(kv => kv.Value).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
            ["subagentCalls"] = SubagentToolCalls,
            ["readCalls"] = ReadCalls + ShellReadCalls,
            ["readToolCalls"] = ReadCalls,
            ["shellReadCalls"] = ShellReadCalls,
            ["distinctFilesRead"] = FilesRead.Count,
            ["editCalls"] = EditCalls,
            ["distinctFilesEdited"] = FilesEdited.Count,
            ["searchCalls"] = SearchCalls,
            ["shellCalls"] = ShellCalls,
            ["buildCommands"] = BuildCommands,
            ["testCommands"] = TestCommands,
            ["migrationCommands"] = MigrationCommands,
            ["filesRead"] = new JsonArray([.. FilesRead.Order().Select(f => (JsonNode)f)]),
            ["filesEdited"] = new JsonArray([.. FilesEdited.Order().Select(f => (JsonNode)f)])
        },
        ["modelUsage"] = ModelUsage?.DeepClone()
    };
}

// ------------------------------------------------------------------------------------------------
// Grader: build the workspace, then run baseline + hidden task tests against its app
// ------------------------------------------------------------------------------------------------

// Finds the files a shell command prints: cat/head/tail/type/more/less/Get-Content/gc, and sed -n. Commands are
// split on && ; || and newlines; a reader that only receives a pipe (`dotnet build | tail -5`) reads no files.
// `cd` is followed so relative paths resolve, and globs are expanded against the workspace.
static class ShellReads
{
    private static readonly HashSet<string> Readers = new(StringComparer.OrdinalIgnoreCase)
    {
        "cat", "head", "tail", "type", "more", "less", "Get-Content", "gc", "sed"
    };

    // Options whose next token is a value, not a file.
    private static readonly HashSet<string> ValueOptions = new(StringComparer.Ordinal)
    {
        "-n", "-c", "--lines", "--bytes", "-TotalCount", "-Tail", "-Head", "-First", "-Last", "-Encoding", "-Path", "-LiteralPath"
    };

    public static List<string> Files(string command, string workspace)
    {
        List<string> files = [];
        string cwd = workspace;

        foreach (string segment in Regex.Split(command, @"&&|\|\||;|\r?\n"))
        {
            string firstStage = segment.Split('|')[0];
            List<string> tokens = Tokenize(firstStage);
            if (tokens.Count == 0)
            {
                continue;
            }

            string verb = tokens[0];
            if (verb.Equals("cd", StringComparison.OrdinalIgnoreCase) || verb.Equals("Set-Location", StringComparison.OrdinalIgnoreCase))
            {
                if (tokens.Count > 1)
                {
                    cwd = Resolve(cwd, tokens[1]);
                }

                continue;
            }

            if (!Readers.Contains(verb))
            {
                continue;
            }

            List<string> args = [.. tokens.Skip(1)];
            if (verb == "sed")
            {
                // Only `sed -n '10,40p' file` prints a file; `sed -i` edits it.
                if (!args.Contains("-n") || args.Any(a => a.StartsWith("-i", StringComparison.Ordinal)))
                {
                    continue;
                }

                int script = args.FindIndex(a => !a.StartsWith('-'));
                if (script >= 0)
                {
                    args.RemoveAt(script);
                }
            }

            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (ValueOptions.Contains(a))
                {
                    if (!a.EndsWith("Path", StringComparison.Ordinal))
                    {
                        i++;
                    }

                    continue;
                }

                // Options, line counts, redirects (2>/dev/null) and shell variables ($f) are not files.
                if (a.StartsWith('-') || a.StartsWith('+') || a.All(char.IsDigit) || a.Contains('>') || a.Contains('<') || a.Contains('$'))
                {
                    continue;
                }

                foreach (string part in a.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    files.AddRange(Expand(Resolve(cwd, part)));
                }
            }
        }

        return files;
    }

    private static List<string> Tokenize(string text)
    {
        List<string> tokens = [];
        var current = new StringBuilder();
        char quote = '\0';
        bool any = false;

        foreach (char c in text)
        {
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
                else current.Append(c);
            }
            else if (c is '"' or '\'')
            {
                quote = c;
                any = true;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (current.Length > 0 || any)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    any = false;
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0 || any)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    private static string Resolve(string cwd, string path)
    {
        // Git Bash spells C:\ as /c/.
        Match drive = Regex.Match(path, "^/([a-zA-Z])/");
        if (drive.Success)
        {
            path = drive.Groups[1].Value + ":/" + path[3..];
        }

        try
        {
            return Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(cwd, path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    private static IEnumerable<string> Expand(string path)
    {
        if (path.IndexOfAny(['*', '?']) < 0)
        {
            return [path];
        }

        // Expand one path segment at a time, so `src/*/Bookings/*.cs` works too.
        string root = Path.GetPathRoot(path) ?? "";
        IEnumerable<string> current = [root];
        string[] segments = path[root.Length..].Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

        for (int i = 0; i < segments.Length; i++)
        {
            string segment = segments[i];
            bool last = i == segments.Length - 1;
            bool wild = segment.IndexOfAny(['*', '?']) >= 0;

            current = current.SelectMany(dir =>
            {
                if (!Directory.Exists(dir))
                {
                    return Enumerable.Empty<string>();
                }

                if (!wild)
                {
                    return [Path.Combine(dir, segment)];
                }

                return last
                    ? Directory.EnumerateFiles(dir, segment)
                    : Directory.EnumerateDirectories(dir, segment);
            }).ToList();
        }

        return current.Where(File.Exists);
    }
}

// Claude Code keeps per-folder state (auto memory, session files) in <config>/projects/<slug>, where the
// slug is the working directory with every non-alphanumeric character replaced by '-'. Each workspace has
// a unique path, so no run can read another run's folder. This audit proves it: it records whatever the
// session left behind, keeps a copy with the run's results and deletes the folder, so ~/.claude stays clean.
sealed record MemoryAudit(string ProjectDir, List<string> Files)
{
    public static MemoryAudit CheckAndClean(string workspace, string resultDir)
    {
        string config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } dir
            ? dir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        string slug = Regex.Replace(Path.GetFullPath(workspace).TrimEnd('\\', '/'), "[^A-Za-z0-9]", "-");
        string projectDir = Path.Combine(config, "projects", slug);

        if (!Directory.Exists(projectDir))
        {
            return new MemoryAudit(projectDir, []);
        }

        List<string> files = [.. Directory.EnumerateFiles(projectDir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(projectDir, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];

        Fs.CopyDirectory(projectDir, Path.Combine(resultDir, "claude-project"));
        Fs.TryDelete(projectDir);
        return new MemoryAudit(projectDir, files);
    }

    public JsonObject ToJson() => new()
    {
        ["projectDir"] = ProjectDir,
        ["files"] = Files.Count,
        ["memoryFiles"] = Files.Count(f => f.StartsWith("memory/", StringComparison.Ordinal)),
        ["paths"] = new JsonArray([.. Files.Select(f => (JsonNode?)JsonValue.Create(f))])
    };
}

sealed record Grade(
    bool BuildSucceeded, int BuildWarnings, int BuildErrors,
    int BaselinePassed, int BaselineTotal, int TaskPassed, int TaskTotal,
    List<string> FailedTests)
{
    public bool Correct => BuildSucceeded && BaselineTotal > 0 && BaselinePassed == BaselineTotal && TaskTotal > 0 && TaskPassed == TaskTotal;

    public JsonObject ToJson() => new()
    {
        ["correct"] = Correct,
        ["buildSucceeded"] = BuildSucceeded,
        ["buildWarnings"] = BuildWarnings,
        ["buildErrors"] = BuildErrors,
        ["baselinePassed"] = BaselinePassed,
        ["baselineTotal"] = BaselineTotal,
        ["taskPassed"] = TaskPassed,
        ["taskTotal"] = TaskTotal,
        ["failedTests"] = new JsonArray([.. FailedTests.Select(f => (JsonNode)f)])
    };
}

static class Grader
{
    public static async Task<Grade> Run(Bench bench, string workspace, string task, string outputDir)
    {
        // 1. Does the agent's solution build cleanly (analyzers are errors in these apps)?
        ProcResult build = await Proc.Run("dotnet", ["build", "RoomBookings.slnx", "-nologo", "--no-incremental"], workspace, quiet: true);
        File.WriteAllText(Path.Combine(outputDir, "build.txt"), build.Output);
        int warnings = CountMatches(build.Output, ": warning ");
        int errors = CountMatches(build.Output, ": error ");

        // 2. Hidden suite in a private copy, so parallel runs never share bin/obj.
        string grader = Path.Combine(Path.GetDirectoryName(workspace)!, "grader");
        Fs.TryDelete(grader);
        Fs.CopyDirectory(bench.Acceptance, grader);

        string appProject = Path.Combine(workspace, "src", "Web.Api", "Web.Api.csproj");
        string trx = Path.Combine(outputDir, "grade.trx");
        ProcResult test = await Proc.Run(
            "dotnet",
            [
                "test", Path.Combine(grader, "AcceptanceTests.csproj"),
                $"-p:AppProject={appProject}",
                "--filter", $"Category=Baseline|Category={task}",
                "--logger", "trx;LogFileName=grade.trx",
                "--results-directory", outputDir,
                "-nologo"
            ],
            grader,
            quiet: true,
            timeout: TimeSpan.FromMinutes(15));
        File.WriteAllText(Path.Combine(outputDir, "grade.txt"), test.Output);
        Fs.TryDelete(grader);

        int baselinePassed = 0, baselineTotal = 0, taskPassed = 0, taskTotal = 0;
        List<string> failed = [];

        if (File.Exists(trx))
        {
            XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
            foreach (XElement r in XDocument.Load(trx).Descendants(ns + "UnitTestResult"))
            {
                string name = r.Attribute("testName")?.Value ?? "";
                bool passed = r.Attribute("outcome")?.Value == "Passed";
                bool isBaseline = name.Contains(".Baseline.", StringComparison.Ordinal);

                if (isBaseline) { baselineTotal++; if (passed) baselinePassed++; }
                else { taskTotal++; if (passed) taskPassed++; }

                if (!passed)
                {
                    failed.Add(name.Replace("AcceptanceTests.", "", StringComparison.Ordinal));
                }
            }
        }

        return new Grade(build.ExitCode == 0, warnings, errors, baselinePassed, baselineTotal, taskPassed, taskTotal, failed);
    }

    private static int CountMatches(string text, string needle) =>
        text.Split('\n').Where(l => l.Contains(needle, StringComparison.Ordinal)).Distinct().Count();
}

// ------------------------------------------------------------------------------------------------
// Reporting
// ------------------------------------------------------------------------------------------------

sealed record RunRow(
    string RunId, string Task, string Arch, int Run, string Model, bool AgentsMd, bool Correct,
    int TaskPassed, int TaskTotal, int BaselinePassed, int BaselineTotal,
    double Cost, long TotalTokens, long OutputTokens, long CacheReadTokens, long FreshInputTokens, long PeakContext,
    double WallSeconds, double ApiSeconds, double ToolSeconds, int Turns, int ToolCalls,
    int ReadCalls, int FilesRead, int SearchCalls, int EditCalls, int FilesEdited, int ShellCalls, int Builds, int Tests,
    int DiffFiles, int DiffSourceFiles, int DiffAdded, int DiffRemoved, int PermissionDenials, bool TimedOut, int MemoryFiles)
{
    public static RunRow From(JsonNode r)
    {
        JsonNode c = r["claude"]!;
        JsonNode tk = c["tokens"]!;
        JsonNode tools = c["tools"]!;
        JsonNode d = r["diff"]!;
        JsonNode g = r["grade"]!;

        return new RunRow(
            S(r["runId"]), S(r["task"]), S(r["arch"]), I(r["run"]), S(r["model"]), B(r["agentsMd"]), B(g["correct"]),
            I(g["taskPassed"]), I(g["taskTotal"]), I(g["baselinePassed"]), I(g["baselineTotal"]),
            D(c["costUsd"]), L(tk["total"]), L(tk["output"]), L(tk["cacheRead"]), L(tk["input"]) + L(tk["cacheCreation"]), L(tk["peakContext"]),
            D(r["wallSeconds"]), L(c["durationApiMs"]) / 1000.0, L(c["toolTimeMs"]) / 1000.0, I(c["numTurns"]), I(tools["calls"]),
            I(tools["readCalls"]), I(tools["distinctFilesRead"]), I(tools["searchCalls"]), I(tools["editCalls"]), I(tools["distinctFilesEdited"]),
            I(tools["shellCalls"]), I(tools["buildCommands"]), I(tools["testCommands"]),
            I(d["files"]), I(d["sourceFiles"]), I(d["added"]), I(d["removed"]), I(c["permissionDenials"]), B(r["timedOut"]),
            I(r["memory"]?["files"]));

        static string S(JsonNode? n) => n?.ToString() ?? "";
        static int I(JsonNode? n) => n is null ? 0 : (int)n.GetValue<double>();
        static long L(JsonNode? n) => n is null ? 0 : (long)n.GetValue<double>();
        static double D(JsonNode? n) => n?.GetValue<double>() ?? 0;
        static bool B(JsonNode? n) => n?.GetValue<bool>() ?? false;
    }
}

static class ReportWriter
{
    private sealed record Metric(string Name, Func<RunRow, double> Value, string Format, bool LowerIsBetter = true);

    private static readonly Metric[] Metrics =
    [
        new("Cost ($)", r => r.Cost, "F2"),
        new("Total tokens", r => r.TotalTokens, "N0"),
        new("Fresh input tokens", r => r.FreshInputTokens, "N0"),
        new("Cache-read tokens", r => r.CacheReadTokens, "N0"),
        new("Output tokens", r => r.OutputTokens, "N0"),
        new("Peak context", r => r.PeakContext, "N0"),
        new("Wall time (s)", r => r.WallSeconds, "F0"),
        new("Model time (s)", r => r.ApiSeconds, "F0"),
        new("Tool time (s)", r => r.ToolSeconds, "F0"),
        new("Turns", r => r.Turns, "F0"),
        new("Tool calls", r => r.ToolCalls, "F0"),
        new("Read calls", r => r.ReadCalls, "F0"),
        new("Distinct files read", r => r.FilesRead, "F0"),
        new("Grep/Glob calls", r => r.SearchCalls, "F0"),
        new("Edit calls", r => r.EditCalls, "F0"),
        new("Files changed (src)", r => r.DiffSourceFiles, "F0"),
        new("Lines added", r => r.DiffAdded, "F0"),
        new("Build commands", r => r.Builds, "F0"),
        new("Test commands", r => r.Tests, "F0")
    ];

    public static string Markdown(List<RunRow> rows, string scope)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"# CA vs VSA agent benchmark: {scope}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{rows.Count} runs · models: {string.Join(", ", rows.Select(r => r.Model).Distinct())} · medians unless noted");
        sb.AppendLine();

        // Headline: per task, CA vs VSA side by side on the metrics that matter most.
        sb.AppendLine("## Headline");
        sb.AppendLine();
        sb.AppendLine("| Task | Arch | Runs | Correct | Cost ($) | Total tokens | Output tokens | Peak context | Wall time (s) | Turns | Files read | Files changed |");
        sb.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var group in rows.GroupBy(r => (r.Task, r.Arch)).OrderBy(g => g.Key.Task).ThenBy(g => g.Key.Arch))
        {
            List<RunRow> g = [.. group];
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"| {group.Key.Task} | {group.Key.Arch} | {g.Count} | {g.Count(r => r.Correct)}/{g.Count} | " +
                $"{Median(g, r => r.Cost):F2} | {Median(g, r => r.TotalTokens):N0} | {Median(g, r => r.OutputTokens):N0} | " +
                $"{Median(g, r => r.PeakContext):N0} | {Median(g, r => r.WallSeconds):F0} | {Median(g, r => r.Turns):F0} | " +
                $"{Median(g, r => r.FilesRead):F0} | {Median(g, r => r.DiffSourceFiles):F0} |");
        }

        // VSA relative to CA, per task and overall.
        string[] arches = [.. rows.Select(r => r.Arch).Distinct().Order()];
        if (arches.Contains("ca") && arches.Contains("vsa"))
        {
            sb.AppendLine();
            sb.AppendLine("## VSA vs CA (ratio of medians; < 1.00 means VSA used less)");
            sb.AppendLine();
            string[] tasks = [.. rows.Select(r => r.Task).Distinct().Order()];
            sb.AppendLine("| Metric | " + string.Join(" | ", tasks) + " | All tasks (sum of medians) |");
            sb.AppendLine("| --- |" + string.Concat(Enumerable.Repeat(" ---: |", tasks.Length + 1)));
            foreach (Metric m in Metrics)
            {
                var cells = tasks.Select(t => Ratio(
                    Median(rows.Where(r => r.Task == t && r.Arch == "vsa"), m.Value),
                    Median(rows.Where(r => r.Task == t && r.Arch == "ca"), m.Value)));
                double vsaSum = tasks.Sum(t => Median(rows.Where(r => r.Task == t && r.Arch == "vsa"), m.Value));
                double caSum = tasks.Sum(t => Median(rows.Where(r => r.Task == t && r.Arch == "ca"), m.Value));
                sb.AppendLine($"| {m.Name} | {string.Join(" | ", cells)} | {Ratio(vsaSum, caSum)} |");
            }
        }

        // Full detail: median (min–max) for every metric.
        sb.AppendLine();
        sb.AppendLine("## Detail: median (min–max)");
        foreach (var task in rows.GroupBy(r => r.Task).OrderBy(g => g.Key))
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"### {task.Key}");
            sb.AppendLine();
            string[] taskArches = [.. task.Select(r => r.Arch).Distinct().Order()];
            sb.AppendLine("| Metric | " + string.Join(" | ", taskArches) + " |");
            sb.AppendLine("| --- |" + string.Concat(Enumerable.Repeat(" ---: |", taskArches.Length)));
            foreach (Metric m in Metrics)
            {
                var cells = taskArches.Select(a =>
                {
                    List<RunRow> g = [.. task.Where(r => r.Arch == a)];
                    string F(double v) => v.ToString(m.Format, CultureInfo.InvariantCulture);
                    return g.Count == 1 ? F(m.Value(g[0])) : $"{F(Median(g, m.Value))} ({F(g.Min(m.Value))}–{F(g.Max(m.Value))})";
                });
                sb.AppendLine($"| {m.Name} | {string.Join(" | ", cells)} |");
            }

            List<RunRow> failing = [.. task.Where(r => !r.Correct)];
            if (failing.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Incorrect runs: " + string.Join(", ", failing.Select(r =>
                    $"{r.Arch}-{r.Run} (baseline {r.BaselinePassed}/{r.BaselineTotal}, task {r.TaskPassed}/{r.TaskTotal}{(r.TimedOut ? ", timed out" : "")})")));
            }

            int denials = task.Sum(r => r.PermissionDenials);
            if (denials > 0)
            {
                sb.AppendLine();
                sb.AppendLine(CultureInfo.InvariantCulture, $"Note: {denials} tool calls were denied by the permission allowlist in this task. Consider --yolo.");
            }

            List<RunRow> leftovers = [.. task.Where(r => r.MemoryFiles > 0)];
            if (leftovers.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Note: these sessions wrote Claude Code project state (memory or session files); see claude-project/ in each run folder: " +
                              string.Join(", ", leftovers.Select(r => $"{r.Arch}-{r.Run} ({r.MemoryFiles} files)")));
            }
        }

        return sb.ToString();
    }

    public static string Csv(List<RunRow> rows)
    {
        var sb = new StringBuilder();
        var props = typeof(RunRow).GetProperties();
        sb.AppendLine(string.Join(',', props.Select(p => p.Name)));
        foreach (RunRow row in rows)
        {
            sb.AppendLine(string.Join(',', props.Select(p => Convert.ToString(p.GetValue(row), CultureInfo.InvariantCulture))));
        }

        return sb.ToString();
    }

    private static double Median(IEnumerable<RunRow> rows, Func<RunRow, double> value)
    {
        double[] sorted = [.. rows.Select(value).Order()];
        if (sorted.Length == 0)
        {
            return double.NaN;
        }

        int mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    private static string Ratio(double vsa, double ca) =>
        double.IsNaN(vsa) || double.IsNaN(ca) || ca == 0 ? "–" : (vsa / ca).ToString("F2", CultureInfo.InvariantCulture);
}

// ------------------------------------------------------------------------------------------------
// Plumbing
// ------------------------------------------------------------------------------------------------

sealed class BenchException(string message) : Exception(message);

sealed record Bench(string Root)
{
    public string Apps => Path.Combine(Root, "apps");
    public string Acceptance => Path.Combine(Root, "acceptance");
    public string Tasks => Path.Combine(Root, "spec", "tasks");
    public string Results => Path.Combine(Root, "results");

    public static Bench Locate(string? root)
    {
        string? dir = root ?? Directory.GetCurrentDirectory();
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir, "spec", "tasks")) && Directory.Exists(Path.Combine(dir, "apps")))
            {
                return new Bench(Path.GetFullPath(dir));
            }

            dir = Path.GetDirectoryName(dir);
        }

        throw new BenchException("Run this from inside the benchmark folder (it needs spec/tasks and apps/), or pass --root.");
    }

    public string[] ResolveTasks(string spec) =>
        spec.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? [.. Directory.EnumerateFiles(Tasks, "T*.md").Select(f => Path.GetFileName(f)[..3]).Order()]
            : [.. spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => t.ToUpperInvariant())];

    public string TaskFile(string task) =>
        Directory.EnumerateFiles(Tasks, $"{task}-*.md").FirstOrDefault()
        ?? throw new BenchException($"No task file for {task} in {Tasks}");
}

sealed record Cli(string Command, Dictionary<string, string?> Options)
{
    public static Cli Parse(string[] args)
    {
        string command = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : "help";
        Dictionary<string, string?> options = new(StringComparer.OrdinalIgnoreCase);
        for (int i = command == "help" ? 0 : 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            string key = args[i][2..];
            bool hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
            options[key] = hasValue ? args[++i] : null;
        }

        return new Cli(command, options);
    }

    public string? Get(string key) => Options.GetValueOrDefault(key);

    public bool Has(string key) => Options.ContainsKey(key);
}

sealed record ProcResult(int ExitCode, string Output, bool TimedOut);

static class Proc
{
    public static async Task<ProcResult> Run(
        string file,
        IEnumerable<string> args,
        string cwd,
        bool quiet = false,
        string? stdin = null,
        TimeSpan? timeout = null,
        Action<string>? onStdout = null,
        string? stderrFile = null,
        Dictionary<string, string?>? env = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = Resolve(file),
            WorkingDirectory = cwd,
            RedirectStandardInput = stdin is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        // .cmd shims (npm installs) have to go through cmd.exe.
        if (psi.FileName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
        {
            psi.ArgumentList.Add("/d");
            psi.ArgumentList.Add("/s");
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(psi.FileName);
            psi.FileName = "cmd.exe";
        }

        foreach (string arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        foreach ((string key, string? value) in env ?? [])
        {
            psi.Environment[key] = value;
        }

        using var process = new Process { StartInfo = psi };
        var output = new StringBuilder();
        var stderr = new StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            onStdout?.Invoke(e.Data);
            if (onStdout is null) lock (output) output.AppendLine(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderr) stderr.AppendLine(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        if (stdin is not null)
        {
            await process.StandardInput.WriteAsync(stdin);
            process.StandardInput.Close();
        }

        bool timedOut = false;
        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromHours(2));
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            timedOut = true;
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
        }

        if (stderrFile is not null)
        {
            File.WriteAllText(stderrFile, stderr.ToString());
        }
        else
        {
            output.Append(stderr);
        }

        if (!quiet && process.ExitCode != 0)
        {
            Console.Error.WriteLine(output.ToString());
        }

        return new ProcResult(timedOut ? -1 : process.ExitCode, output.ToString(), timedOut);
    }

    private static string Resolve(string file)
    {
        if (!OperatingSystem.IsWindows() || Path.HasExtension(file))
        {
            return file;
        }

        string[] dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (string ext in new[] { ".exe", ".cmd", ".bat" })
        {
            foreach (string dir in dirs)
            {
                string candidate = Path.Combine(dir.Trim('"'), file + ext);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return file;
    }
}

static class Fs
{
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", ".vs", ".idea", "TestResults", ".git" };

    public static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(Skip.Contains);

    public static void CopyDirectory(string source, string target, string[]? exclude = null)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (string dir in Directory.EnumerateDirectories(source))
        {
            string name = Path.GetFileName(dir);
            if (Skip.Contains(name) || (exclude?.Contains(name, StringComparer.OrdinalIgnoreCase) ?? false))
            {
                continue;
            }

            CopyDirectory(dir, Path.Combine(target, name));
        }
    }

    public static void TryDelete(string dir)
    {
        if (!Directory.Exists(dir))
        {
            return;
        }

        foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal); // git object files are read-only
        }

        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
            // A build server may still hold a handle; leave it for the OS temp cleanup.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

static class Json
{
    public static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
}
