//
// Copyright ical.net project maintainers and contributors.
// Licensed under the MIT license.
//

// Runs the V5 and V6 benchmarks and writes an HTML comparison report. See readme.md.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var root = ScriptDirectory();
var artifacts = Path.Combine(root, "BenchmarkDotNet.Artifacts");
var v5Version = "5.2.4";
var filter = "*";
var output = Path.Combine(artifacts, "report.html");

for (var i = 0; i < args.Length; i += 2)
{
    var value = i + 1 < args.Length ? args[i + 1] : null;
    switch (args[i])
    {
        case "--v5-version" when value is not null: v5Version = value; break;
        case "--filter" when value is not null: filter = value; break;
        case "--output" when value is not null: output = Path.GetFullPath(value); break;
        default:
            Console.Error.WriteLine("Usage: dotnet run report.cs -- [--v5-version 5.2.4] [--filter '*'] [--output report.html]");
            return 1;
    }
}

// BenchmarkDotNet builds its own child project, which only sees the version as an environment variable.
Environment.SetEnvironmentVariable("IcalNetVersion", v5Version);

Console.WriteLine("Checking that both versions produce the same results...");
var checks = await Task.WhenAll(Task.Run(() => Check("V5")), Task.Run(() => Check("V6")));
var (v5Check, v6Check) = (checks[0], checks[1]);
if (v5Check != v6Check)
{
    Console.Error.WriteLine($"Results differ, so the timings are not comparable.\n  v5: {v5Check}\n  v6: {v6Check}");
    return 1;
}

var (v5, host) = RunBenchmarks("V5");
var (v6, _) = RunBenchmarks("V6");

var commit = Run("git", root, true, "describe", "--tags", "--always", "--dirty").Trim();

// Benchmarks that only exist in v6 are compared with the closest v5 flow.
var baselines = new Dictionary<string, string>
{
    ["LoadLegacy"] = "Load",
    ["SerializeLegacy"] = "Serialize",
    ["SerializeToStreamAsync"] = "SerializeToStream",
};

var rows = v6.Values
    .Where(r => v5.ContainsKey(baselines.GetValueOrDefault(r.Method, r.Method)))
    .Select(r => (V5: v5[baselines.GetValueOrDefault(r.Method, r.Method)], V6: r))
    .OrderBy(r => baselines.ContainsKey(r.V6.Method))
    .ToList();

if (rows.Count == 0)
{
    Console.Error.WriteLine($"No benchmark matching '{filter}' ran in both versions.");
    return 1;
}

var noisy = rows.Where(r => r.V5.StdDev > r.V5.Mean * 0.05 || r.V6.StdDev > r.V6.Mean * 0.05).Select(r => r.V6.Title).ToList();
var warning = noisy.Count > 0
    ? $"Unstable timings (standard deviation above 5%): {string.Join("; ", noisy)}. Rerun on an idle machine connected to power."
    : "";

Directory.CreateDirectory(Path.GetDirectoryName(output)!);
File.WriteAllText(output, Render());
Console.WriteLine($"Report written to {output}");
if (warning != "")
    Console.WriteLine(warning);
return 0;

string Check(string project)
    => Run("dotnet", Path.Combine(root, project), true, "run", "-c", "Release", "--", "check")
        .Split('\n').Last(l => l.StartsWith("events=")).Trim();

(Dictionary<string, Result>, string) RunBenchmarks(string project)
{
    Console.WriteLine($"Running {project} benchmarks...");
    var directory = Path.Combine(artifacts, project);
    if (Directory.Exists(directory))
        Directory.Delete(directory, true);

    Run("dotnet", Path.Combine(root, project), false,
        "run", "-c", "Release", "--", "--filter", filter, "--exporters", "briefjson", "--artifacts", directory);

    var file = Directory.GetFiles(Path.Combine(directory, "results"), "*.json").Single();
    using var json = JsonDocument.Parse(File.ReadAllText(file));

    var results = json.RootElement.GetProperty("Benchmarks").EnumerateArray()
        .Select(b => new Result(
            b.GetProperty("Method").GetString()!,
            b.GetProperty("MethodTitle").GetString()!.Trim('\''),
            b.GetProperty("Statistics").GetProperty("Mean").GetDouble(),
            b.GetProperty("Statistics").GetProperty("StandardDeviation").GetDouble(),
            b.GetProperty("Memory").GetProperty("BytesAllocatedPerOperation").GetDouble()))
        .ToDictionary(r => r.Method);

    var info = json.RootElement.GetProperty("HostEnvironmentInfo");
    return (results, string.Join(", ", new[] { "ProcessorName", "OsVersion", "RuntimeVersion" }
        .Select(p => info.GetProperty(p).GetString())) + $", BenchmarkDotNet {info.GetProperty("BenchmarkDotNetVersion").GetString()}");
}

string Render()
{
    var shared = rows.Where(r => !baselines.ContainsKey(r.V6.Method)).ToList();
    var headline = shared.Count > 0 ? shared : rows;
    var speedups = headline.Select(r => r.V5.Mean / r.V6.Mean).ToList();
    var max = rows.Max(r => r.V5.Mean / r.V6.Mean);

    var bars = new List<string>();
    var table = new List<string>();
    foreach (var (a, b) in rows)
    {
        var speedup = a.Mean / b.Mean;
        var title = WebUtility.HtmlEncode(b.Title);
        var css = speedup < 1 ? "slow" : "fast";
        bars.Add($"""<div class="row"><span>{title}</span><div class="track"><div class="fill {css}" style="width:{speedup / max * 100:F1}%"></div></div><b>{speedup:F2}×</b></div>""");
        table.Add($"<tr><td>{title}</td><td>{Time(a)}</td><td>{Time(b)}</td><td class=\"{css}\">{speedup:F2}×</td><td>{Memory(a)}</td><td>{Memory(b)}</td><td>{b.Allocated / a.Allocated:P0}</td></tr>");
    }

    return $$"""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Ical.Net v5 vs v6 performance</title>
<style>
:root{color-scheme:light dark;--mute:light-dark(#555a63,#9db3a6);--fast:light-dark(#007a48,#2fc98a);--slow:light-dark(#c0341d,#ff7a62);--track:light-dark(#eef1f0,#1c2a23);--line:light-dark(#dfe3e6,#2a3a32)}
*{box-sizing:border-box}
body{margin:0 auto;max-width:1100px;padding:32px 20px;font:16px/1.5 system-ui,sans-serif;background:light-dark(#fff,#0b130f);color:light-dark(#0b0b10,#e8f3ec)}
h1{font-size:36px;line-height:1.1;margin:0 0 12px}h2{margin:36px 0 14px}
p,li{color:var(--mute);max-width:75ch}
.warning{color:var(--slow);font-weight:600}
.row{display:grid;grid-template-columns:minmax(0,17em) minmax(0,1fr) 4em;gap:12px;align-items:center;margin:8px 0}.row b{text-align:right}
.track{background:var(--track);height:22px}.fill{height:100%}.fill.fast{background:var(--fast)}.fill.slow{background:var(--slow)}
.scroll{overflow-x:auto}table{border-collapse:collapse;width:100%;font-size:15px}
th,td{padding:8px 10px;border-bottom:1px solid var(--line);text-align:right;white-space:nowrap}th:first-child,td:first-child{text-align:left}
td.fast{color:var(--fast);font-weight:600}td.slow{color:var(--slow);font-weight:600}
</style>
</head>
<body>
<h1>Ical.Net v5 vs v6 performance</h1>
<p>v6 runs at {{speedups.Min():F1}}× to {{speedups.Max():F1}}× the speed of v5 across {{headline.Count}} flows. Ical.Net {{WebUtility.HtmlEncode(v5Version)}} (NuGet) is compared with this repository at {{WebUtility.HtmlEncode(commit)}}.</p>
{{(warning == "" ? "" : $"<p class=\"warning\">{WebUtility.HtmlEncode(warning)}</p>")}}
<h2>Speedup</h2>
{{string.Join('\n', bars)}}
<p>v5 mean time divided by v6 mean time. Above 1× means v6 is faster.</p>
<h2>Results</h2>
<div class="scroll"><table>
<thead><tr><th>Flow</th><th>v5 time</th><th>v6 time</th><th>Speedup</th><th>v5 memory</th><th>v6 memory</th><th>v6 / v5 memory</th></tr></thead>
<tbody>
{{string.Join('\n', table)}}
</tbody>
</table></div>
<p>Times are mean ± standard deviation. The obsolete v6 APIs are compared with the matching v5 flow, and SerializeAsync with v5's synchronous stream serializer.</p>
<h2>Method</h2>
<ul>
<li>Generated calendar with 200 events, 50 of them recurring, in one time zone. The code is in Benchmarks.cs.</li>
<li>Stream benchmarks discard their output, so they exclude I/O.</li>
<li>Both versions produced the same event and occurrence counts: {{WebUtility.HtmlEncode(v5Check)}}.</li>
<li>{{WebUtility.HtmlEncode(host)}}.</li>
<li>Generated {{DateTime.Now:yyyy-MM-dd HH:mm}}. Results come from one machine and vary with hardware and load.</li>
</ul>
</body>
</html>
""";
}

static string Time(Result r) => r.Mean >= 1e6
    ? $"{r.Mean / 1e6:F2} ± {r.StdDev / 1e6:F2} ms"
    : $"{r.Mean / 1e3:F1} ± {r.StdDev / 1e3:F1} µs";

static string Memory(Result r) => r.Allocated >= 1024 * 1024
    ? $"{r.Allocated / 1024 / 1024:F2} MB"
    : $"{r.Allocated / 1024:F1} KB";

static string Run(string command, string workingDirectory, bool capture, params string[] arguments)
{
    var info = new ProcessStartInfo(command, arguments)
    {
        WorkingDirectory = workingDirectory,
        RedirectStandardOutput = capture,
    };
    using var process = Process.Start(info)!;
    var text = capture ? process.StandardOutput.ReadToEnd() : "";
    process.WaitForExit();
    if (process.ExitCode != 0)
    {
        Console.Error.WriteLine(text);
        Console.Error.WriteLine($"{command} {string.Join(' ', arguments)} failed with exit code {process.ExitCode}.");
        Environment.Exit(1);
    }
    return text;
}

static string ScriptDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

record Result(string Method, string Title, double Mean, double StdDev, double Allocated);
