using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Islet.Platform.Media;

namespace Islet.Platform.Tests.Media;

public sealed class FfmpegTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("islet-ffmpeg-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task A_download_with_the_wrong_hash_is_deleted_and_refused()
    {
        var zip = Path.Combine(_folder, "ffmpeg.zip");
        using var download = new MemoryStream(Encoding.UTF8.GetBytes("not the real build"));
        (await Ffmpeg.SaveVerifiedAsync(download, zip, Ffmpeg.Sha256, null, TestContext.Current.CancellationToken)).ShouldBeFalse();
        File.Exists(zip).ShouldBeFalse();
    }

    [Fact]
    public async Task A_matching_download_is_kept_and_only_ffmpeg_exe_is_unpacked()
    {
        var bytes = MakeZip(("ffmpeg-9.0.2-essentials_build/bin/ffmpeg.exe", "exe"), ("ffmpeg-9.0.2-essentials_build/bin/ffplay.exe", "other"), ("../evil.txt", "outside"));
        var zip = Path.Combine(_folder, "ffmpeg.zip");
        long reported = 0;
        using (var download = new MemoryStream(bytes))
        {
            (await Ffmpeg.SaveVerifiedAsync(download, zip, Convert.ToHexStringLower(SHA256.HashData(bytes)), new Progress<long>(n => reported = n), TestContext.Current.CancellationToken)).ShouldBeTrue();
        }

        var exe = Ffmpeg.ExePath(Path.Combine(_folder, "tools"));
        Ffmpeg.Unpack(zip, exe).ShouldBeTrue();
        File.ReadAllText(exe).ShouldBe("exe");
        Directory.GetFiles(Path.GetDirectoryName(exe)!).Length.ShouldBe(1);
        File.Exists(Path.Combine(_folder, "evil.txt")).ShouldBeFalse();
    }

    [Fact]
    public void Arguments_never_overwrite_and_quote_paths()
    {
        var mp3 = Ffmpeg.Targets.Single(t => t.Name == "MP3");
        var args = Ffmpeg.Arguments(@"C:\My Music\song.wav", @"C:\My Music\song.mp3", mp3);
        args.ShouldStartWith("-hide_banner -nostdin -n -i \"C:\\My Music\\song.wav\"");
        args.ShouldEndWith("\"C:\\My Music\\song.mp3\"");
        args.ShouldContain("libmp3lame");
    }

    [Fact]
    public void Progress_comes_from_duration_and_time_lines()
    {
        Ffmpeg.ParseDuration("  Duration: 00:01:02.50, start: 0.000000, bitrate: 1411 kb/s").ShouldBe(TimeSpan.FromSeconds(62.5));
        Ffmpeg.ParseTime("size=     512KiB time=00:00:31.20 bitrate= 134.4kbits/s speed=62x").ShouldBe(TimeSpan.FromSeconds(31.2));
        Ffmpeg.ParseTime("Press [q] to stop").ShouldBeNull();
    }

    [Fact]
    public void Audio_files_are_offered_audio_formats_and_video_files_everything()
    {
        Ffmpeg.TargetsFor(@"C:\a\voice.m4a").Select(t => t.Name).ShouldBe(["MP3", "M4A", "WAV"]);
        Ffmpeg.TargetsFor(@"C:\a\clip.MOV").Count().ShouldBe(5);
        Ffmpeg.TargetsFor(@"C:\a\notes.txt").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wav_converts_to_mp3_with_progress_when_ffmpeg_is_present()
    {
        // The real build is downloaded only on the owner's request; tests use one given by path.
        var exe = Environment.GetEnvironmentVariable("ISLET_TEST_FFMPEG") ?? string.Empty;
        if (!File.Exists(exe))
        {
            Assert.Skip("Set ISLET_TEST_FFMPEG to an ffmpeg.exe to run this.");
        }

        var wav = Path.Combine(_folder, "tone.wav");
        WriteTone(wav, seconds: 2);
        var seen = new List<double>();
        var output = await Ffmpeg.ConvertAsync(exe, wav, Ffmpeg.Targets.Single(t => t.Name == "MP3"), new SyncProgress(seen.Add), TestContext.Current.CancellationToken);

        output.ShouldNotBeNull();
        Path.GetExtension(output).ShouldBe(".mp3");
        new FileInfo(output).Length.ShouldBeGreaterThan(1000);
        seen.ShouldNotBeEmpty();
        seen.Max().ShouldBeGreaterThan(0.5);
    }

    private static byte[] MakeZip(params (string Name, string Text)[] entries)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return memory.ToArray();
    }

    // 16-bit mono 44.1 kHz, a 440 Hz sine.
    private static void WriteTone(string path, int seconds)
    {
        const int rate = 44100;
        var samples = rate * seconds;
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + (samples * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (var i = 0; i < samples; i++)
        {
            writer.Write((short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 12000));
        }
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
