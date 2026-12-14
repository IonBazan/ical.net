# Version benchmarks

Runs the same benchmarks against Ical.Net v5 (NuGet package) and v6 (the `Ical.Net` project in this repository), so the two can be compared on common flows: loading and serializing a calendar, building events, and expanding occurrences.

`Benchmarks.cs` is shared. The `V5` and `V6` projects compile it with a `V5` or `V6` symbol, which selects the API each version needs. In v6 the recommended static `CalendarSerializer` API is used, with extra rows for the obsolete `Calendar.Load` and instance serializer.

Check that both versions produce the same results (event and occurrence counts) before comparing times:

```bash
dotnet run -c Release --project V5 -- check
dotnet run -c Release --project V6 -- check
```

Run the benchmarks:

```bash
dotnet run -c Release --project V5 -- --filter '*'
dotnet run -c Release --project V6 -- --filter '*'
```

The v5 package version defaults to 5.2.4 and can be changed with `-p:IcalNetVersion=<version>`.
