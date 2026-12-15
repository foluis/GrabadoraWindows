using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Captura.DotNet;

internal sealed class WaveTrack(string path, WaveFormat format, long startedAt, bool syncToVideo = false) : IDisposable
{
    private const int SampleRate = 48000;
    private static readonly byte[] Silence = new byte[16 * 1024];
    private readonly WaveFileWriter writer = new(path, format);
    private long lastPacketPosition;
    private long lastArrival;
    private bool hasPacket;
    private long segmentOffset;
    private readonly object gate = new();
    private bool closed;

    public long TotalFrames { get; private set; }
    public long SignalPackets { get; private set; }

    // A resumed device reports absolute QPC timestamps. Rebase its first packet
    // to the end of the previous segment so that no paused silence is inserted.
    public void BeginSegment(long timestamp)
    {
        segmentOffset = TotalFrames;
        startedAt = timestamp;
        lastPacketPosition = lastArrival = 0;
        hasPacket = false;
        closed = false;
    }

    public void EndSegment()
    {
        // Wait for the last callback to finish before reading the final frame count.
        lock (gate) closed = true;
    }

    public void Write(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        lock (gate)
            if (!closed)
                WritePacket(buffer, flags, qpcPosition);
    }

    private void WritePacket(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long qpcPosition)
    {
        var now = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(startedAt, now);
        var originQpc = (double)startedAt * TimeSpan.TicksPerSecond / Stopwatch.Frequency;
        var packetTime = TimeSpan.FromTicks((long)(qpcPosition - originQpc));
        var packetFrames = buffer.Length / format.BlockAlign;
        var estimatedStart = segmentOffset + Frames(elapsed) - packetFrames;
        var validTimestamp = (flags & AudioClientBufferFlags.TimestampError) == 0
            && qpcPosition > lastPacketPosition
            && packetTime >= TimeSpan.FromMilliseconds(-250)
            && (elapsed - packetTime).Duration() < TimeSpan.FromSeconds(1);

        if (validTimestamp)
        {
            var packetFrame = segmentOffset + Frames(packetTime);
            // Ignore routine clock variation. Use the shared clock to place starts and real gaps.
            if (!hasPacket || packetFrame - TotalFrames >= SampleRate / 50)
                PadTo(packetFrame);

            if (!hasPacket && packetFrame < segmentOffset)
            {
                var framesBeforeStart = (int)Math.Min(segmentOffset - packetFrame, packetFrames);
                buffer = buffer[(framesBeforeStart * format.BlockAlign)..];
            }
            else if (syncToVideo && hasPacket && packetFrames > 1 && TotalFrames - packetFrame > SampleRate / 50)
            {
                // A fast device can otherwise drift hundreds of milliseconds ahead of the
                // compositor in a long meeting. Correct gradually on reliable timestamps.
                buffer = buffer[format.BlockAlign..];
            }

            lastPacketPosition = qpcPosition;
        }
        else if (!hasPacket || Stopwatch.GetElapsedTime(lastArrival, now) > TimeSpan.FromMilliseconds(150))
        {
            // Some drivers do not provide usable packet positions. Estimate gaps from callback time.
            PadTo(estimatedStart);
        }

        hasPacket = true;
        lastArrival = now;
        if (buffer.IsEmpty)
            return;

        writer.Write(buffer);
        TotalFrames += buffer.Length / format.BlockAlign;
        if ((flags & AudioClientBufferFlags.Silent) == 0)
            SignalPackets++;
    }

    public void PadTo(long targetFrames)
    {
        while (TotalFrames < targetFrames)
        {
            var frames = (int)Math.Min(targetFrames - TotalFrames, Silence.Length / format.BlockAlign);
            writer.Write(Silence.AsSpan(0, frames * format.BlockAlign));
            TotalFrames += frames;
        }
    }

    public static long Frames(TimeSpan elapsed) => (long)Math.Round(elapsed.TotalSeconds * SampleRate);

    public void Dispose() => writer.Dispose();
}
