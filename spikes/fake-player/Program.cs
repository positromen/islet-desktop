// Test harness: publishes a real GSMTC media session (title, artist, artwork, 3-minute track)
// so Islet's music mode can be checked without touching the owner's apps.
// Usage: FakePlayer "<title>" "<artist>" <seconds> <volume 0-1>
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Streams;

var title = args.Length > 0 ? args[0] : "A very long test track title that needs to scroll in the island";
var artist = args.Length > 1 ? args[1] : "Islet Test Band";
var seconds = args.Length > 2 ? int.Parse(args[2]) : 180;
var volume = args.Length > 3 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 0;

var dir = AppContext.BaseDirectory;
var wav = Path.Combine(Path.GetTempPath(), $"islet-fake-{seconds}.wav");
if (!File.Exists(wav))
{
    WriteTone(wav, seconds);
}

var player = new MediaPlayer { Volume = volume, IsMuted = volume <= 0 };
var item = new MediaPlaybackItem(MediaSource.CreateFromStorageFile(await StorageFile.GetFileFromPathAsync(wav)));
var props = item.GetDisplayProperties();
props.Type = MediaPlaybackType.Music;
props.MusicProperties.Title = title;
props.MusicProperties.Artist = artist;
props.MusicProperties.AlbumTitle = "Test Album";
var cover = Path.Combine(dir, "cover.png");
if (File.Exists(cover))
{
    props.Thumbnail = RandomAccessStreamReference.CreateFromFile(await StorageFile.GetFileFromPathAsync(cover));
}

item.ApplyDisplayProperties(props);
player.Source = item;
var smtc = player.SystemMediaTransportControls;
smtc.ButtonPressed += (_, e) => Console.WriteLine($"button {e.Button}");
player.Play();
Console.WriteLine($"playing \"{title}\" by {artist}; Ctrl+C to stop");
await Task.Delay(TimeSpan.FromSeconds(seconds + 10));

static void WriteTone(string path, int seconds)
{
    const int rate = 22050;
    using var w = new BinaryWriter(File.Create(path));
    var samples = rate * seconds;
    w.Write("RIFF"u8.ToArray()); w.Write(36 + (samples * 2)); w.Write("WAVEfmt "u8.ToArray());
    w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
    w.Write("data"u8.ToArray()); w.Write(samples * 2);
    for (var i = 0; i < samples; i++)
    {
        // A slow chord so a visualizer has something to show.
        var t = i / (double)rate;
        var v = (Math.Sin(2 * Math.PI * 110 * t) * 0.4) + (Math.Sin(2 * Math.PI * 440 * t) * 0.3 * (0.5 + (0.5 * Math.Sin(t * 3)))) + (Math.Sin(2 * Math.PI * 2500 * t) * 0.15 * (0.5 + (0.5 * Math.Sin(t * 7))));
        w.Write((short)(v * 9000));
    }
}
