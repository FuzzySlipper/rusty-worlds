using System.Diagnostics;
using System.Text.Json;
using Crossroads.Words;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>
/// End-to-end proofs for <c>scripts/play.sh qa</c> (<see cref="QaBridge"/>): strict Channel 1 NDJSON stdio interface,
/// Navigation/Summary/TooFar pruning on real Crossroads scenes, idempotent <c>requestId</c> handling, and silent
/// Channel 2 artifact capture (<c>trajectory.jsonl</c>, <c>violations.jsonl</c>, <c>repro.json</c>, <c>repro.txt</c>, <c>meta.json</c>).
/// </summary>
public sealed class QaBridgeTests
{
    [Fact]
    public void Qa_bridge_runs_street_over_ndjson_with_zero_channel_2_leakage_and_writes_artifacts()
    {
        string outDir = Path.Combine(Path.GetTempPath(), $"crossroads-qa-bridge-{Guid.NewGuid():N}");
        try
        {
            string input = string.Join('\n',
            [
                """{"op":"observe"}""",
                """{"op":"act","command":"go stall","requestId":"r1"}""",
                """{"op":"act","command":"search stall","requestId":"r2"}""",
                """{"op":"act","command":"take bread 1","requestId":"r3"}""",
                """{"op":"act","command":"take bread 1","requestId":"r3"}""",
                """{"op":"status","requestId":"r3"}""",
                """{"op":"close"}""",
            ]) + "\n";

            using StringReader reader = new(input);
            using StringWriter stdout = new();
            using StringWriter stderr = new();

            int exitCode = QaBridge.Run(
                new QaBridgeOptions(Scene: "street", Seed: "qa-street-1", OutDir: outDir, MaxActions: 40, MapRadius: 10),
                reader,
                stdout,
                stderr);

            Assert.Equal(0, exitCode);
            string[] lines = stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.Equal(7, lines.Length);

            // 1. Observe response: strictly Channel 1, includes Navigation + Summary, prunes TooFar, zero Channel 2 fields.
            using (JsonDocument observeDoc = JsonDocument.Parse(lines[0]))
            {
                JsonElement root = observeDoc.RootElement;
                Assert.True(root.GetProperty("ok").GetBoolean());
                Assert.Equal("observe", root.GetProperty("op").GetString());
                Assert.False(root.TryGetProperty("truth", out _));
                Assert.False(root.TryGetProperty("violations", out _));

                Observation obs = Observation.FromJson(root.GetProperty("observation").GetRawText());
                Assert.Equal("street", obs.Scene);
                Assert.NotNull(obs.Navigation);
                Assert.NotNull(obs.Navigation!.Map);
                Assert.NotNull(obs.Summary);
                Assert.DoesNotContain(obs.Actions, a => a.RefusalKind == RefusalKind.TooFar);
                Assert.DoesNotContain(obs.Sees, s => s.Name == "bed");
            }

            // 2. Duplicate retry on r3 returns duplicate:true without re-executing.
            using (JsonDocument firstTake = JsonDocument.Parse(lines[3]))
            using (JsonDocument retryTake = JsonDocument.Parse(lines[4]))
            {
                Assert.False(firstTake.RootElement.GetProperty("duplicate").GetBoolean());
                Assert.True(retryTake.RootElement.GetProperty("duplicate").GetBoolean());
                Observation afterTake = Observation.FromJson(firstTake.RootElement.GetProperty("observation").GetRawText());
                Assert.Contains("bread", afterTake.Summary?.Pack ?? "", StringComparison.OrdinalIgnoreCase);
            }

            // 3. Status query confirms r3 completed.
            using (JsonDocument statusDoc = JsonDocument.Parse(lines[5]))
            {
                Assert.True(statusDoc.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal("completed", statusDoc.RootElement.GetProperty("request").GetProperty("outcome").GetString());
            }

            // 4. Close response reports steps and played time.
            using (JsonDocument closeDoc = JsonDocument.Parse(lines[6]))
            {
                Assert.True(closeDoc.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal("close", closeDoc.RootElement.GetProperty("op").GetString());
                Assert.Equal(4, closeDoc.RootElement.GetProperty("steps").GetInt32());
            }

            // 5. Channel 2 artifacts exist and are well-formed; zero violations on clean street flow.
            string trajectoryFile = Path.Combine(outDir, "trajectory.jsonl");
            string violationsFile = Path.Combine(outDir, "violations.jsonl");
            string reproJsonFile = Path.Combine(outDir, "repro.json");
            string reproTxtFile = Path.Combine(outDir, "repro.txt");
            string metaFile = Path.Combine(outDir, "meta.json");

            Assert.True(File.Exists(trajectoryFile));
            Assert.True(File.Exists(violationsFile));
            Assert.True(File.Exists(reproJsonFile));
            Assert.True(File.Exists(reproTxtFile));
            Assert.True(File.Exists(metaFile));

            Assert.Equal(4, File.ReadAllLines(trajectoryFile).Length);
            Assert.Empty(File.ReadAllLines(violationsFile));

            QaRepro repro = QaRepro.FromJson(File.ReadAllText(reproJsonFile));
            Assert.Equal(("street", "qa-street-1"), (repro.Metadata.Scene, repro.Metadata.Seed));
            Assert.Equal(3, repro.Steps.Count); // duplicate retry is not appended to repro transcript
            Assert.Contains("take bread 1", File.ReadAllText(reproTxtFile), StringComparison.Ordinal);

            using JsonDocument metaDoc = JsonDocument.Parse(File.ReadAllText(metaFile));
            Assert.Equal(0, metaDoc.RootElement.GetProperty("violationCount").GetInt32());
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public void Qa_bridge_subprocess_handles_wagon_reports_and_malformed_json_gracefully()
    {
        string outDir = Path.Combine(Path.GetTempPath(), $"crossroads-qa-proc-{Guid.NewGuid():N}");
        try
        {
            ProcessStartInfo start = new(Environment.ProcessPath!)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Crossroads.Words.dll"));
            start.ArgumentList.Add("qa");
            start.ArgumentList.Add("wagon");
            start.ArgumentList.Add("--seed");
            start.ArgumentList.Add("wagon-proc-1");
            start.ArgumentList.Add("--out");
            start.ArgumentList.Add(outDir);

            using Process process = Process.Start(start)!;
            process.StandardInput.WriteLine("not valid json");
            process.StandardInput.WriteLine("""{"op":"act","command":"wait 30","requestId":"w1"}""");
            process.StandardInput.WriteLine("""{"op":"act","command":"go dispatch","requestId":"w2"}""");
            process.StandardInput.WriteLine("""{"op":"act","command":"read dispatch","requestId":"w3"}""");
            process.StandardInput.WriteLine("""{"op":"observe"}""");
            process.StandardInput.WriteLine("""{"op":"close"}""");
            process.StandardInput.Close();

            string stdout = process.StandardOutput.ReadToEnd();
            string stderr = process.StandardError.ReadToEnd();
            Assert.True(process.WaitForExit(60_000), $"Crossroads.Words qa timed out. stderr: {stderr}");
            Assert.Equal(0, process.ExitCode);

            string[] lines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.Equal(6, lines.Length);

            // Malformed line returns ok:false without crashing the session.
            using (JsonDocument badDoc = JsonDocument.Parse(lines[0]))
                Assert.False(badDoc.RootElement.GetProperty("ok").GetBoolean());

            // Observe after reading dispatch carries the stale report with zero live-position leakage.
            using (JsonDocument obsDoc = JsonDocument.Parse(lines[4]))
            {
                Observation obs = Observation.FromJson(obsDoc.RootElement.GetProperty("observation").GetRawText());
                Assert.Contains(obs.Reports, r => r.Kind == "report" && r.Matter == "wagon");
                Assert.DoesNotContain("heading north", lines[4], StringComparison.OrdinalIgnoreCase);
            }

            Assert.Empty(File.ReadAllLines(Path.Combine(outDir, "violations.jsonl")));
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public void Qa_bridge_act_acknowledge_advances_cursor_and_handles_yard_scene()
    {
        string input = string.Join('\n',
        [
            """{"op":"observe"}""",
            """{"op":"act","command":"wait 0.5","requestId":"y1","acknowledge":true}""",
            """{"op":"act","command":"wait 0.5","requestId":"y2","acknowledge":true}""",
            """{"op":"peek"}""",
            """{"op":"close"}""",
        ]) + "\n";

        using StringReader reader = new(input);
        using StringWriter stdout = new();
        using StringWriter stderr = new();

        int exitCode = QaBridge.Run(new QaBridgeOptions(Scene: "yard", Seed: "yard-ack-1"), reader, stdout, stderr);
        Assert.Equal(0, exitCode);

        string[] lines = stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(5, lines.Length);

        using JsonDocument peekDoc = JsonDocument.Parse(lines[3]);
        Observation peek = Observation.FromJson(peekDoc.RootElement.GetProperty("observation").GetRawText());
        Assert.Equal("yard", peek.Scene);
        Assert.Empty(peek.Changes);
    }

    [Fact]
    public void Qa_bridge_wagon_travel_surfaces_while_held_choices_and_help_returns_text()
    {
        string outDir = Path.Combine(Path.GetTempPath(), $"crossroads-qa-wagon-travel-{Guid.NewGuid():N}");
        try
        {
            string input = string.Join('\n',
            [
                """{"op":"act","command":"help travel","requestId":"h1","acknowledge":true}""",
                """{"op":"act","command":"travel forward","requestId":"t1","acknowledge":true}""",
                """{"op":"act","command":"travel step-down","requestId":"t2","acknowledge":true}""",
                """{"op":"close"}""",
            ]) + "\n";

            using StringReader reader = new(input);
            using StringWriter stdout = new();
            using StringWriter stderr = new();

            int exitCode = QaBridge.Run(new QaBridgeOptions(Scene: "wagon", Seed: "wagon-travel-1", OutDir: outDir), reader, stdout, stderr);
            Assert.Equal(0, exitCode);

            string[] lines = stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.Equal(4, lines.Length);

            // help travel returns full help text on RequestStatus.Came.
            using (JsonDocument helpDoc = JsonDocument.Parse(lines[0]))
            {
                string came = helpDoc.RootElement.GetProperty("request").GetProperty("came").GetString() ?? "";
                Assert.Contains("travel", came, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("step-down", came, StringComparison.OrdinalIgnoreCase);
            }

            // While travelling (heldBy=travelling), Plain+WhileHeld choices (travel halt, travel step-down) are advertised available!
            using (JsonDocument travelDoc = JsonDocument.Parse(lines[1]))
            {
                Observation obs = Observation.FromJson(travelDoc.RootElement.GetProperty("observation").GetRawText());
                Assert.Equal("travelling", obs.Holds.HeldBy);
                Assert.Contains(obs.Actions, a => a.Command == "travel step-down" && a.Available);
                Assert.Contains(obs.Actions, a => a.Command == "travel halt" && a.Available);
            }

            // Stepping down clears travelling with zero violations!
            using (JsonDocument stepDownDoc = JsonDocument.Parse(lines[2]))
            {
                Observation obs = Observation.FromJson(stepDownDoc.RootElement.GetProperty("observation").GetRawText());
                Assert.Null(obs.Holds.HeldBy);
            }

            Assert.Empty(File.ReadAllLines(Path.Combine(outDir, "violations.jsonl")));
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public void Qa_bridge_street_loose_pickups_and_eating_preserve_item_conservation()
    {
        string outDir = Path.Combine(Path.GetTempPath(), $"crossroads-qa-street-cons-{Guid.NewGuid():N}");
        try
        {
            string input = string.Join('\n',
            [
                """{"op":"act","command":"go key","requestId":"k1","acknowledge":true}""",
                """{"op":"act","command":"take key","requestId":"k2","acknowledge":true}""",
                """{"op":"act","command":"go stall","requestId":"s1","acknowledge":true}""",
                """{"op":"act","command":"search stall","requestId":"s2","acknowledge":true}""",
                """{"op":"act","command":"take bread 1","requestId":"s3","acknowledge":true}""",
                """{"op":"act","command":"eat bread","requestId":"s4","acknowledge":true}""",
                """{"op":"close"}""",
            ]) + "\n";

            using StringReader reader = new(input);
            using StringWriter stdout = new();
            using StringWriter stderr = new();

            int exitCode = QaBridge.Run(new QaBridgeOptions(Scene: "street", Seed: "street-cons-1", OutDir: outDir), reader, stdout, stderr);
            Assert.Equal(0, exitCode);
            Assert.Empty(File.ReadAllLines(Path.Combine(outDir, "violations.jsonl")));
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }
}
