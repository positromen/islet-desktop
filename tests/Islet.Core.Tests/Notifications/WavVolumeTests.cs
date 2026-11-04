using System.Buffers.Binary;
using Islet.Core.Notifications;

namespace Islet.Core.Tests.Notifications;

public sealed class WavVolumeTests
{
    /// <summary>A minimal mono 16-bit PCM .wav holding <paramref name="samples"/>.</summary>
    private static byte[] Wav(params short[] samples)
    {
        var data = samples.Length * 2;
        var bytes = new byte[44 + data];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), 36 + data);
        "WAVEfmt "u8.CopyTo(bytes.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), 44100);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), 88200);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(34), 16);
        "data"u8.CopyTo(bytes.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), data);
        for (var i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(44 + (i * 2)), samples[i]);
        }

        return bytes;
    }

    private static short Sample(byte[] wav, int i) => BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44 + (i * 2)));

    [Fact]
    public void Half_volume_halves_every_sample_and_leaves_the_original_alone()
    {
        var original = Wav(1000, -2000, short.MaxValue);
        var half = WavVolume.Scale(original, 0.5);
        (Sample(half, 0), Sample(half, 1), Sample(half, 2)).ShouldBe(((short)500, (short)-1000, (short)16384));
        Sample(original, 0).ShouldBe((short)1000);
        half.AsSpan(0, 44).SequenceEqual(original.AsSpan(0, 44)).ShouldBeTrue();
    }

    [Fact]
    public void Full_volume_and_files_that_arent_pcm_wav_pass_through()
    {
        var wav = Wav(1000);
        WavVolume.Scale(wav, 1.0).ShouldBeSameAs(wav);
        byte[] notWav = [1, 2, 3];
        WavVolume.Scale(notWav, 0.5).ShouldBeSameAs(notWav);
        var floatWav = Wav(1000);
        BinaryPrimitives.WriteInt16LittleEndian(floatWav.AsSpan(20), 3);
        Sample(WavVolume.Scale(floatWav, 0.5), 0).ShouldBe((short)1000);
    }

    [Fact]
    public void Every_bundled_sound_name_is_a_real_file_with_a_real_header()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Islet.App", "Assets", "Sounds");
        foreach (var name in NotificationPolicy.BundledSounds)
        {
            var bytes = File.ReadAllBytes(Path.Combine(folder, name + ".wav"));
            bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8).ShouldBeTrue(name);
            WavVolume.Scale(bytes, 0.5).ShouldNotBeSameAs(bytes);
        }
    }
}
