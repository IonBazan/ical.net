//
// Copyright ical.net project maintainers and contributors.
// Licensed under the MIT license.
//

using System.IO;
using System.Text;
using Ical.Net.DataTypes;
using Ical.Net.Serialization;
using NUnit.Framework;

namespace Ical.Net.Tests;

internal class CalendarReaderTests
{
    private class OneByteStream(byte[] buffer) : MemoryStream(buffer)
    {
        public override int Read(byte[] buffer, int offset, int count)
            => base.Read(buffer, offset, 1);
    }

    [Test]
    public void ReadsUntilEntireContentLineIsBuffered()
    {
        var data = """
            DESCRIPTION:This line is folded
              and ends here

            """u8;

        // Stream reads one byte at a time. This is to verify
        // that the reader will read from the stream repeatedly
        // until an entire content line is found.
        var stream = new OneByteStream(data.ToArray());
        var reader = new CalendarReader(stream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.ReadContentLine(), Is.True);
            Assert.That(reader.ReadName(), Is.EqualTo("DESCRIPTION"));
            Assert.That(reader.GetTextValue(), Is.EqualTo("This line is folded and ends here"));
        }
    }

    [TestCase("20250102")]
    [TestCase("20250102T030405")]
    [TestCase("20250102T030405Z")]
    [TestCase("20250102T030405\0Z")]
    [TestCase("20250102\0 and more text after the end")]
    [TestCase("20250102T030405Z and more text")]
    [TestCase("2025010\u00e9")]
    [TestCase("\u00e920250102")]
    [TestCase("20250102T03040\u00e9")]
    public void TryGetDateTimeMatchesParsingTheDecodedValue(string value)
    {
        var reader = new CalendarReader(new MemoryStream(Encoding.UTF8.GetBytes($"DTSTART:{value}\r\n")));
        Assert.That(reader.ReadContentLine(), Is.True);
        Assert.That(reader.ReadName(), Is.EqualTo("DTSTART"));

        var expectedSuccess = CalDateTime.TryParse(value, "Europe/Vienna", out var expected);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reader.TryGetDateTime("Europe/Vienna", out var actual), Is.EqualTo(expectedSuccess));
            Assert.That(actual, Is.EqualTo(expected));
        }
    }
}
