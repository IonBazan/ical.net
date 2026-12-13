//
// Copyright ical.net project maintainers and contributors.
// Licensed under the MIT license.
//

using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Ical.Net.CalendarComponents;

namespace Ical.Net.Serialization;

public partial class CalendarSerializer
{
    private const int FlushThreshold = 16 * 1024;

    public static string Serialize<T>(
        T component,
        CalendarSerializerOptions? options = null) where T : CalendarComponent
    {
        var buffer = new ArrayBufferWriter<byte>();

        Serialize(new CalendarWriter(buffer), component, options ?? new(), null, buffer);

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static void Serialize(
        Stream utf8Destination,
        CalendarComponent component,
        CalendarSerializerOptions? options = null)
    {
        var buffer = new ArrayBufferWriter<byte>();

        Serialize(new CalendarWriter(buffer), component, options ?? new(), utf8Destination, buffer);

        utf8Destination.Write(buffer.WrittenSpan);
        utf8Destination.Flush();
    }

    private static void Serialize(
        CalendarWriter writer,
        CalendarComponent component,
        CalendarSerializerOptions options,
        Stream? destination,
        ArrayBufferWriter<byte> buffer)
    {
        BeginComponent(writer, component, options);

        // Write children
        foreach (var child in component.Children)
        {
            if (child is CalendarComponent childComponent)
            {
                Serialize(writer, childComponent, options, destination, buffer);
            }
        }

        EndComponent(writer, component);

        if (destination is not null && buffer.WrittenCount >= FlushThreshold)
        {
            destination.Write(buffer.WrittenSpan);
            buffer.ResetWrittenCount();
        }
    }

    public static async Task SerializeAsync(
        Stream utf8Destination,
        CalendarComponent component,
        CalendarSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var pipeWriter = PipeWriter.Create(utf8Destination, new StreamPipeWriterOptions(leaveOpen: true));

        var writer = new CalendarWriter(pipeWriter);
        await SerializeAsync(writer, pipeWriter, component, options ?? new(), cancellationToken).ConfigureAwait(false);

        // Completing writes the remaining data and flushes the stream
        await pipeWriter.CompleteAsync().ConfigureAwait(false);
    }

    public static async Task SerializeAsync(
        PipeWriter utf8Destination,
        CalendarComponent component,
        CalendarSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var writer = new CalendarWriter(utf8Destination);
        await SerializeAsync(writer, utf8Destination, component, options ?? new(), cancellationToken).ConfigureAwait(false);

        await utf8Destination.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SerializeAsync(
        CalendarWriter writer,
        PipeWriter pipeWriter,
        CalendarComponent component,
        CalendarSerializerOptions options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        BeginComponent(writer, component, options);

        // Write children
        foreach (var child in component.Children)
        {
            if (child is CalendarComponent childComponent)
            {
                await SerializeAsync(writer, pipeWriter, childComponent, options, cancellationToken).ConfigureAwait(false);
            }
        }

        EndComponent(writer, component);

        if (!pipeWriter.CanGetUnflushedBytes || pipeWriter.UnflushedBytes >= FlushThreshold)
        {
            await pipeWriter.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static void BeginComponent(
        CalendarWriter writer,
        CalendarComponent component,
        CalendarSerializerOptions options)
    {
        writer.WriteRawContentLine("BEGIN"u8, component.Name);

        IEnumerable<ICalendarProperty> properties = component.Properties;
        if (options.OrderComponentProperties)
        {
            properties = properties.OrderBy(x => x.Name);
        }

        // Write properties
        foreach (var property in properties)
        {
            // Validate component properties
            if (!component.ShouldSerializeProperty(property))
            {
                continue;
            }

            var converter = options.GetConverter(property.Name);

            converter.WriteProperty(writer, property);
        }
    }

    private static void EndComponent(CalendarWriter writer, CalendarComponent component)
        => writer.WriteRawContentLine("END"u8, component.Name);
}
