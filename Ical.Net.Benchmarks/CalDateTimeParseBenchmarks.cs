//
// Copyright ical.net project maintainers and contributors.
// Licensed under the MIT license.
//

using System.IO;
using System.Linq;
using System.Text;
using BenchmarkDotNet.Attributes;
using Ical.Net.DataTypes;
using Ical.Net.Serialization;

namespace Ical.Net.Benchmarks;

[MemoryDiagnoser]
public class CalDateTimeParseBenchmarks
{
    private const int EventCount = 100;

    private static readonly byte[] EventsWithoutDtStart = CreateCalendar(string.Empty);
    private static readonly byte[] EventsWithDtStart = CreateCalendar("DTSTART;TZID=Europe/Berlin:20250102T030405\r\n");

    private static byte[] CreateCalendar(string dtStartLine) =>
        Encoding.UTF8.GetBytes("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n"
            + string.Concat(Enumerable.Repeat($"BEGIN:VEVENT\r\nUID:1\r\n{dtStartLine}END:VEVENT\r\n", EventCount))
            + "END:VCALENDAR\r\n");

    [Benchmark]
    public CalDateTime? ParseDateOnly() => CalDateTime.TryParse("20250102", null, out var dt) ? dt : null;

    [Benchmark]
    public CalDateTime? ParseFloating() => CalDateTime.TryParse("20250102T030405", "Europe/Berlin", out var dt) ? dt : null;

    [Benchmark]
    public CalDateTime? ParseUtc() => CalDateTime.TryParse("20250102T030405Z", null, out var dt) ? dt : null;

    [Benchmark]
    public Calendar Load100EventsWithoutDtStart() => CalendarSerializer.Deserialize<Calendar>(new MemoryStream(EventsWithoutDtStart));

    [Benchmark]
    public Calendar Load100EventsWithDtStart() => CalendarSerializer.Deserialize<Calendar>(new MemoryStream(EventsWithDtStart));
}
