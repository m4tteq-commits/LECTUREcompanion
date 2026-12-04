using System.Buffers.Binary;

namespace LectureCompanion.Services;

public sealed record AudioProbe(
    long DurationMs,
    int? SampleRate,
    int? Channels,
    string Container);

/// <summary>
/// Lightweight, dependency-free audio metadata probe used for import and tests.
/// The player itself uses Media Foundation, so a format this parser does not
/// understand still plays; only the stored duration is left at zero.
/// </summary>
public static class AudioMetadataReader
{
    public static AudioProbe Read(string path)
    {
        if (!File.Exists(path))
        {
            return new AudioProbe(0, null, null, "unknown");
        }

        var extension = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            return extension switch
            {
                ".wav" => ReadWav(path),
                ".m4a" => ReadMp4(path),
                ".mp3" => ReadMp3(path),
                ".flac" => ReadFlac(path),
                ".aac" => ReadAdts(path),
                _ => new AudioProbe(0, null, null, extension.TrimStart('.')),
            };
        }
        catch (Exception ex) when (ex is IOException or EndOfStreamException or ArgumentException)
        {
            return new AudioProbe(0, null, null, extension.TrimStart('.'));
        }
    }

    private static AudioProbe ReadWav(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (new string(reader.ReadChars(4)) != "RIFF")
        {
            return new AudioProbe(0, null, null, "wav");
        }

        _ = reader.ReadUInt32();
        if (new string(reader.ReadChars(4)) != "WAVE")
        {
            return new AudioProbe(0, null, null, "wav");
        }

        int? channels = null;
        int? sampleRate = null;
        uint byteRate = 0;
        uint dataSize = 0;
        while (stream.Position + 8 <= stream.Length)
        {
            var id = new string(reader.ReadChars(4));
            var size = reader.ReadUInt32();
            var next = stream.Position + size + (size % 2);
            if (id == "fmt " && size >= 16)
            {
                _ = reader.ReadUInt16();
                channels = reader.ReadUInt16();
                sampleRate = reader.ReadInt32();
                byteRate = reader.ReadUInt32();
                _ = reader.ReadUInt16();
                _ = reader.ReadUInt16();
            }
            else if (id == "data")
            {
                dataSize = size;
                break;
            }

            if (next < stream.Position || next > stream.Length)
            {
                break;
            }

            stream.Position = next;
        }

        var duration = byteRate > 0 ? (long)dataSize * 1000 / byteRate : 0;
        return new AudioProbe(duration, sampleRate, channels, "wav");
    }

    private static AudioProbe ReadMp4(string path)
    {
        using var stream = File.OpenRead(path);
        var duration = FindMvhd(stream, 0, stream.Length, depth: 0);
        return new AudioProbe(duration, null, null, "m4a");
    }

    private static long FindMvhd(Stream stream, long start, long end, int depth)
    {
        if (depth > 4)
        {
            return 0;
        }

        var position = start;
        var header = new byte[16];
        while (position + 8 <= end)
        {
            stream.Position = position;
            if (stream.Read(header, 0, 8) < 8)
            {
                break;
            }

            var size = BinaryPrimitives.ReadUInt32BigEndian(header);
            var type = System.Text.Encoding.ASCII.GetString(header, 4, 4);
            var headerSize = 8L;
            if (size == 1)
            {
                if (stream.Read(header, 8, 8) < 8)
                {
                    break;
                }

                size = (uint)BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(8, 8));
                headerSize = 16;
            }
            else if (size == 0)
            {
                size = (uint)(end - position);
            }

            if (size < headerSize || position + size > end)
            {
                break;
            }

            if (type == "mvhd")
            {
                var duration = ReadTimeBox(stream, position + headerSize, position + size);
                if (duration > 0)
                {
                    return duration;
                }
            }
            else if (type is "moov" or "trak" or "mdia")
            {
                var nested = FindMvhd(stream, position + headerSize, position + size, depth + 1);
                if (nested > 0)
                {
                    return nested;
                }
            }

            position += size;
        }

        return 0;
    }

    private static long ReadTimeBox(Stream stream, long start, long end)
    {
        stream.Position = start;
        var version = stream.ReadByte();
        if (version < 0 || start + 20 > end)
        {
            return 0;
        }

        stream.Position = start + 4;
        Span<byte> buffer = stackalloc byte[20];
        if (version == 1)
        {
            if (stream.Read(buffer[..20]) < 20)
            {
                return 0;
            }

            var timescale = BinaryPrimitives.ReadUInt32BigEndian(buffer[16..20]);
            Span<byte> durationBytes = stackalloc byte[8];
            if (stream.Read(durationBytes) < 8)
            {
                return 0;
            }

            var duration = (long)BinaryPrimitives.ReadUInt64BigEndian(durationBytes);
            return timescale == 0 ? 0 : duration * 1000 / timescale;
        }

        if (stream.Read(buffer[..12]) < 12)
        {
            return 0;
        }

        var scale32 = BinaryPrimitives.ReadUInt32BigEndian(buffer[8..12]);
        Span<byte> duration32 = stackalloc byte[4];
        if (stream.Read(duration32) < 4)
        {
            return 0;
        }

        var duration32Value = BinaryPrimitives.ReadUInt32BigEndian(duration32);
        return scale32 == 0 ? 0 : (long)duration32Value * 1000 / scale32;
    }

    private static AudioProbe ReadMp3(string path)
    {
        using var stream = File.OpenRead(path);
        var audioStart = SkipId3(stream);
        var header = new byte[4];
        stream.Position = audioStart;
        var found = -1L;
        for (var i = 0; i < 64 * 1024 && stream.Position + 4 <= stream.Length; i++)
        {
            if (stream.Read(header, 0, 4) < 4)
            {
                break;
            }

            if (header[0] == 0xFF && (header[1] & 0xE0) == 0xE0)
            {
                found = stream.Position - 4;
                break;
            }

            stream.Position -= 3;
        }

        if (found < 0)
        {
            return new AudioProbe(0, null, null, "mp3");
        }

        var bitrateIndex = (header[2] >> 4) & 0x0F;
        var sampleIndex = (header[2] >> 2) & 0x03;
        var padding = (header[2] >> 1) & 0x01;
        var version = (header[1] >> 3) & 0x03;
        var layer = (header[1] >> 1) & 0x03;
        int[] sampleRates = { 44100, 48000, 32000 };
        var sampleRate = sampleIndex < 3 ? sampleRates[sampleIndex] : 44100;
        if (version == 2)
        {
            sampleRate /= 2;
        }
        else if (version == 0)
        {
            sampleRate /= 4;
        }

        var bitrate = Mp3Bitrate(version, layer, bitrateIndex);
        var samplesPerFrame = version == 3 ? 1152 : 576;
        var frameLength = bitrate > 0 && sampleRate > 0
            ? (layer == 3 ? 144 : 72) * bitrate * 1000 / sampleRate + padding
            : 0;

        var sideInfo = version == 3
            ? (header[3] & 0x01) == 1 ? 32 : 17
            : (header[3] & 0x01) == 1 ? 17 : 9;
        var xingOffset = found + frameLength + sideInfo;
        if (xingOffset + 12 <= stream.Length)
        {
            stream.Position = xingOffset;
            var tag = new byte[4];
            if (stream.Read(tag, 0, 4) == 4 &&
                (System.Text.Encoding.ASCII.GetString(tag) is "Xing" or "Info"))
            {
                var flags = new byte[4];
                if (stream.Read(flags, 0, 4) == 4)
                {
                    var flagsValue = BinaryPrimitives.ReadUInt32BigEndian(flags);
                    if ((flagsValue & 1) != 0)
                    {
                        var frames = new byte[4];
                        if (stream.Read(frames, 0, 4) == 4)
                        {
                            var frameCount = BinaryPrimitives.ReadUInt32BigEndian(frames);
                            var duration = (long)frameCount * samplesPerFrame * 1000 / sampleRate;
                            return new AudioProbe(duration, sampleRate, 2, "mp3");
                        }
                    }
                }
            }
        }

        if (bitrate > 0)
        {
            var bytes = stream.Length - found;
            var duration = bytes * 8 * 1000 / bitrate;
            return new AudioProbe(duration, sampleRate, 2, "mp3");
        }

        return new AudioProbe(0, sampleRate, 2, "mp3");
    }

    private static long SkipId3(Stream stream)
    {
        if (stream.Length < 10)
        {
            return 0;
        }

        Span<byte> header = stackalloc byte[10];
        stream.Position = 0;
        if (stream.Read(header) < 10 ||
            header[0] != 'I' || header[1] != 'D' || header[2] != '3')
        {
            return 0;
        }

        var size = ((header[6] & 0x7F) << 21) |
                   ((header[7] & 0x7F) << 14) |
                   ((header[8] & 0x7F) << 7) |
                   (header[9] & 0x7F);
        return 10L + size;
    }

    private static int Mp3Bitrate(int version, int layer, int index)
    {
        int[][] table =
        {
            new[] { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 },
            new[] { 0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 0 },
            new[] { 0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448, 0 },
        };
        var row = layer switch { 3 => 2, 2 => 1, _ => 0 };
        if (version == 2)
        {
            row = layer == 3 ? 1 : 0;
        }
        else if (version == 0)
        {
            row = 0;
        }

        return index is >= 0 and < 16 ? table[row][index] * 1000 : 0;
    }

    private static AudioProbe ReadFlac(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[4];
        if (stream.Read(header) < 4 ||
            System.Text.Encoding.ASCII.GetString(header) != "fLaC")
        {
            return new AudioProbe(0, null, null, "flac");
        }

        while (stream.Position + 4 <= stream.Length)
        {
            var blockHeader = new byte[4];
            if (stream.Read(blockHeader, 0, 4) < 4)
            {
                break;
            }

            var isLast = (blockHeader[0] & 0x80) != 0;
            var type = blockHeader[0] & 0x7F;
            var length = (blockHeader[1] << 16) | (blockHeader[2] << 8) | blockHeader[3];
            if (type == 0 && length >= 34)
            {
                var info = new byte[34];
                if (stream.Read(info, 0, 34) < 34)
                {
                    break;
                }

                var packed = BinaryPrimitives.ReadUInt64BigEndian(info.AsSpan(10, 8));
                var sampleRate = (int)(packed >> 44);
                var channels = (int)((packed >> 41) & 0x07) + 1;
                var totalSamples = (long)(packed & 0xFFFFFFFFF);
                var duration = sampleRate > 0 ? totalSamples * 1000 / sampleRate : 0;
                return new AudioProbe(duration, sampleRate, channels, "flac");
            }

            stream.Position += length;
            if (isLast)
            {
                break;
            }
        }

        return new AudioProbe(0, null, null, "flac");
    }

    private static AudioProbe ReadAdts(string path)
    {
        int[] sampleRates =
        {
            96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050,
            16000, 12000, 11025, 8000, 7350, 0, 0, 0,
        };

        using var stream = File.OpenRead(path);
        var buffer = new byte[7];
        long frames = 0;
        var sampleRate = 0;
        var channels = 2;
        while (stream.Position + 7 <= stream.Length)
        {
            if (stream.Read(buffer, 0, 7) < 7)
            {
                break;
            }

            if (buffer[0] != 0xFF || (buffer[1] & 0xF0) != 0xF0)
            {
                stream.Position -= 6;
                continue;
            }

            var index = (buffer[2] >> 2) & 0x0F;
            sampleRate = index < sampleRates.Length ? sampleRates[index] : 0;
            channels = ((buffer[2] & 0x01) << 2) | ((buffer[3] >> 6) & 0x03);
            var frameLength = ((buffer[3] & 0x03) << 11) |
                              (buffer[4] << 3) |
                              ((buffer[5] >> 5) & 0x07);
            if (frameLength < 7)
            {
                stream.Position -= 6;
                continue;
            }

            frames++;
            stream.Position += frameLength - 7;
        }

        var duration = sampleRate > 0 ? frames * 1024 * 1000 / sampleRate : 0;
        return new AudioProbe(duration, sampleRate == 0 ? null : sampleRate, channels, "aac");
    }
}
