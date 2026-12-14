//
// Copyright ical.net project maintainers and contributors.
// Licensed under the MIT license.
//

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;
using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Serialization;
#if V6
using NodaTime;
#endif

public static class Fixture
{
    public const string Tz = "Europe/Berlin";

    const string VTimeZone = """
BEGIN:VTIMEZONE
TZID:Europe/Berlin
BEGIN:DAYLIGHT
TZOFFSETFROM:+0100
TZOFFSETTO:+0200
TZNAME:CEST
DTSTART:19700329T020000
RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU
END:DAYLIGHT
BEGIN:STANDARD
TZOFFSETFROM:+0200
TZOFFSETTO:+0100
TZNAME:CET
DTSTART:19701025T030000
RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU
END:STANDARD
END:VTIMEZONE
""";

    static readonly string[] Rules =
    [
        "FREQ=DAILY;COUNT=60",
        "FREQ=WEEKLY;BYDAY=MO,WE,FR",
        "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU;UNTIL=20271231T000000Z",
        "FREQ=MONTHLY;BYDAY=1MO",
        "FREQ=YEARLY",
    ];

    // A typical exported feed: 150 one-off events and 50 recurring ones over two years.
    public static string BuildIcs(int singles = 150, int recurring = 50)
    {
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//bench//EN\r\n");
        sb.Append(VTimeZone.Replace("\n", "\r\n")).Append("\r\n");
        var start = new DateTime(2025, 1, 6, 9, 0, 0);
        for (var i = 0; i < singles + recurring; i++)
        {
            var isRec = i >= singles;
            var d = start.AddDays(isRec ? (i - singles) % 28 : i * 4).AddHours(i % 8);
            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append($"UID:evt-{i}@bench\r\n");
            sb.Append($"DTSTAMP:20250101T000000Z\r\n");
            if (isRec && (i - singles) % 5 == 4)
            {
                sb.Append($"DTSTART;VALUE=DATE:{d:yyyyMMdd}\r\n");
                sb.Append($"DTEND;VALUE=DATE:{d.AddDays(1):yyyyMMdd}\r\n");
            }
            else
            {
                sb.Append($"DTSTART;TZID={Tz}:{d:yyyyMMdd'T'HHmmss}\r\n");
                sb.Append($"DTEND;TZID={Tz}:{d.AddHours(1):yyyyMMdd'T'HHmmss}\r\n");
            }
            sb.Append($"SUMMARY:Meeting number {i} about the quarterly roadmap\r\n");
            sb.Append($"DESCRIPTION:Agenda:\\n- review action items\\n- discuss blockers\\, risks and next steps for item {i}\r\n");
            sb.Append($"LOCATION:Room {i % 12}\\, Building B\r\n");
            sb.Append("ORGANIZER;CN=Alice Example:mailto:alice@example.com\r\n");
            sb.Append("ATTENDEE;CN=Bob Example;ROLE=REQ-PARTICIPANT;PARTSTAT=ACCEPTED:mailto:bob@example.com\r\n");
            sb.Append("ATTENDEE;CN=Carol Example;ROLE=OPT-PARTICIPANT;PARTSTAT=NEEDS-ACTION:mailto:carol@example.com\r\n");
            sb.Append("STATUS:CONFIRMED\r\n");
            if (isRec)
            {
                var rule = Rules[(i - singles) % 5];
                sb.Append($"RRULE:{rule}\r\n");
                if (rule.StartsWith("FREQ=WEEKLY;BYDAY"))
                    sb.Append($"EXDATE;TZID={Tz}:{d.AddDays(14):yyyyMMdd'T'HHmmss}\r\n");
            }
            sb.Append("BEGIN:VALARM\r\nACTION:DISPLAY\r\nDESCRIPTION:Reminder\r\nTRIGGER:-PT15M\r\nEND:VALARM\r\n");
            sb.Append("END:VEVENT\r\n");
        }
        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }
}

public static class Api
{
#if V5
    public static int CountOccurrences(Calendar cal, int y1, int m1, int y2, int m2)
    {
        var end = new CalDateTime(y2, m2, 1, 0, 0, 0, Fixture.Tz);
        return cal.GetOccurrences(new CalDateTime(y1, m1, 1, 0, 0, 0, Fixture.Tz))
            .TakeWhile(o => o.Period.StartTime < end).Count();
    }

    public static int CountOccurrences(CalendarEvent evt, int y1, int m1, int y2, int m2)
    {
        var end = new CalDateTime(y2, m2, 1, 0, 0, 0, Fixture.Tz);
        return evt.GetOccurrences(new CalDateTime(y1, m1, 1, 0, 0, 0, Fixture.Tz))
            .TakeWhile(o => o.Period.StartTime < end).Count();
    }

    public static void SetRule(CalendarEvent e, string rule) => e.RecurrenceRules.Add(new RecurrencePattern(rule));
    public static Calendar Load(string ics) => Calendar.Load(ics)!;
    public static string Serialize(Calendar cal) => new CalendarSerializer().SerializeToString(cal)!;
    public static void Serialize(Calendar cal, Stream stream) => new CalendarSerializer().Serialize(cal, stream);
#else
    static readonly DateTimeZone Zone = DateTimeZoneProviders.Tzdb[Fixture.Tz];

    static ZonedDateTime At(int y, int m) => new LocalDateTime(y, m, 1, 0, 0).InZoneLeniently(Zone);

    public static int CountOccurrences(Calendar cal, int y1, int m1, int y2, int m2)
    {
        var end = At(y2, m2).ToInstant();
        return cal.GetOccurrences(At(y1, m1)).TakeWhile(o => o.Start.ToInstant() < end).Count();
    }

    public static int CountOccurrences(CalendarEvent evt, int y1, int m1, int y2, int m2)
    {
        var end = At(y2, m2).ToInstant();
        return evt.GetOccurrences(At(y1, m1)).TakeWhile(o => o.Start.ToInstant() < end).Count();
    }

    public static void SetRule(CalendarEvent e, string rule) => e.RecurrenceRule = RecurrenceRule.Parse(rule);
    public static Calendar Load(string ics) => CalendarSerializer.Deserialize<Calendar>(ics);
    public static string Serialize(Calendar cal) => CalendarSerializer.Serialize(cal);
    public static void Serialize(Calendar cal, Stream stream) => CalendarSerializer.Serialize(stream, cal);
#endif
}

[MemoryDiagnoser]
[SimpleJob(warmupCount: 3, iterationCount: 15)]
public class Flows
{
    string _ics = null!;
    Calendar _cal = null!;
    CalendarEvent _daily = null!;

    [GlobalSetup]
    public void Setup()
    {
        _ics = Fixture.BuildIcs();
        _cal = Api.Load(_ics);
        _daily = new CalendarEvent
        {
            Start = new CalDateTime(2025, 1, 1, 9, 0, 0, Fixture.Tz),
            End = new CalDateTime(2025, 1, 1, 10, 0, 0, Fixture.Tz),
        };
        Api.SetRule(_daily, "FREQ=DAILY");
    }

    [Benchmark(Description = "Load 200-event calendar")]
    public Calendar Load() => Api.Load(_ics);
#if V6
#pragma warning disable CS0618
    [Benchmark(Description = "Load (obsolete Calendar.Load)")]
    public Calendar LoadLegacy() => Calendar.Load(_ics)!;

    [Benchmark(Description = "Serialize (obsolete instance API)")]
    public string SerializeLegacy() => new CalendarSerializer().SerializeToString(_cal)!;

    [Benchmark(Description = "SerializeAsync to stream")]
    public Task SerializeToStreamAsync() => CalendarSerializer.SerializeAsync(Stream.Null, _cal);
#pragma warning restore CS0618
#endif

    [Benchmark(Description = "Serialize 200-event calendar")]
    public string Serialize() => Api.Serialize(_cal);

    [Benchmark(Description = "Serialize to stream")]
    public void SerializeToStream() => Api.Serialize(_cal, Stream.Null);

    [Benchmark(Description = "Build 50 events + serialize")]
    public string BuildAndSerialize()
    {
        var cal = new Calendar();
        for (var i = 0; i < 50; i++)
        {
            var e = new CalendarEvent
            {
                Uid = $"evt-{i}",
                Summary = $"Meeting {i}",
                Description = "Discuss roadmap, risks and next steps",
                Location = "Room 1",
                Start = new CalDateTime(2026, 1, 1 + i % 28, 9 + i % 8, 0, 0, Fixture.Tz),
                End = new CalDateTime(2026, 1, 1 + i % 28, 10 + i % 8, 0, 0, Fixture.Tz),
            };
            if (i % 5 == 0) Api.SetRule(e, "FREQ=WEEKLY;BYDAY=MO,WE");
            cal.Events.Add(e);
        }
        return Api.Serialize(cal);
    }

    [Benchmark(Description = "Calendar occurrences, 1 month")]
    public int MonthView() => Api.CountOccurrences(_cal, 2026, 1, 2026, 2);

    [Benchmark(Description = "Calendar occurrences, 1 year")]
    public int YearView() => Api.CountOccurrences(_cal, 2026, 1, 2027, 1);

    [Benchmark(Description = "Daily event, 5 years")]
    public int DailyFiveYears() => Api.CountOccurrences(_daily, 2025, 1, 2030, 1);

    [Benchmark(Description = "Load + 1 month occurrences")]
    public int LoadAndMonthView() => Api.CountOccurrences(Api.Load(_ics), 2026, 1, 2026, 2);
}

public static class Program
{
    public static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "check")
        {
            var f = new Flows();
            f.Setup();
            Console.WriteLine($"events={f.Load().Events.Count}; serialized len={f.Serialize().Length}; build len={f.BuildAndSerialize().Length}");
            Console.WriteLine($"month={f.MonthView()} year={f.YearView()} daily5y={f.DailyFiveYears()} loadMonth={f.LoadAndMonthView()}");
            return;
        }
        BenchmarkSwitcher.FromAssembly(typeof(Flows).Assembly).Run(args);
    }
}
