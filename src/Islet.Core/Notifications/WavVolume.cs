using System.Buffers.Binary;

namespace Islet.Core.Notifications;

/// <summary>ACT-15: per-source volume for a .wav, by scaling its 16-bit PCM samples (no audio library).</summary>
public static class WavVolume
{
    /// <summary>A copy with 16-bit PCM samples scaled by <paramref name="gain"/> (0–1); other formats unchanged.</summary>
    public static byte[] Scale(byte[] wav, double gain)
    {
        if (gain >= 0.999 || wav.Length < 44 || !wav.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !wav.AsSpan(8, 4).SequenceEqual("WAVE"u8))
        {
            return wav;
        }

        var copy = (byte[])wav.Clone();
        var offset = 12;
        var pcm16 = false;
        while (offset + 8 <= copy.Length)
        {
            var id = copy.AsSpan(offset, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(copy.AsSpan(offset + 4, 4));
            var body = offset + 8;
            if (size < 0 || body + size > copy.Length)
            {
                break;
            }

            if (id.SequenceEqual("fmt "u8) && size >= 16)
            {
                pcm16 = BinaryPrimitives.ReadInt16LittleEndian(copy.AsSpan(body, 2)) == 1 && BinaryPrimitives.ReadInt16LittleEndian(copy.AsSpan(body + 14, 2)) == 16;
            }
            else if (id.SequenceEqual("data"u8) && pcm16)
            {
                for (var i = body; i + 1 < body + size; i += 2)
                {
                    var sample = BinaryPrimitives.ReadInt16LittleEndian(copy.AsSpan(i, 2));
                    BinaryPrimitives.WriteInt16LittleEndian(copy.AsSpan(i, 2), (short)Math.Clamp(Math.Round(sample * gain), short.MinValue, short.MaxValue));
                }

                return copy;
            }

            offset = body + size + (size & 1);
        }

        return wav;
    }
}
