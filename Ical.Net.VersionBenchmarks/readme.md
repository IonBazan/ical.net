# Version benchmarks

Runs the same benchmarks against Ical.Net v5 (NuGet package) and v6 (the `Ical.Net` project in this repository), so the two can be compared on common flows: loading and serializing a calendar, building events, and expanding occurrences.

`Benchmarks.cs` is shared. The `V5` and `V6` projects compile it with a `V5` or `V6` symbol, which selects the API each version needs. In v6 the recommended static `CalendarSerializer` API is used, with extra rows for the obsolete `Calendar.Load` and instance serializer.

Generate an HTML report from this directory (takes about five minutes, needs only the .NET 10 SDK or later):

```bash
dotnet run report.cs
```

The script checks that both versions agree, runs both suites, and writes `BenchmarkDotNet.Artifacts/report.html`. Close other busy programs and connect to power first. The report warns when timings are unstable. Options go after `--`: `--v5-version 5.2.3`, `--filter '*Serialize*'`, `--output path.html`.

To run the steps by hand, first check that both versions produce the same results (event and occurrence counts) before comparing times:

```bash
dotnet run -c Release --project V5 -- check
dotnet run -c Release --project V6 -- check
```

Run the benchmarks:

```bash
dotnet run -c Release --project V5 -- --filter '*'
dotnet run -c Release --project V6 -- --filter '*'
```

The v5 package version defaults to 5.2.4. Set the `IcalNetVersion` environment variable to change it. Passing it with `-p:` has no effect on the measurements, because BenchmarkDotNet builds the measured process separately.
