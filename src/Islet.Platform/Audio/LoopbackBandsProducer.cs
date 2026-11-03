using System.Runtime.InteropServices;
using Islet.Core.Music;
using Islet.Core.Signals;
using Microsoft.Extensions.Logging;
using NAudio.Wave;

namespace Islet.Platform.Audio;

/// <summary>
/// MUS-07: captures what the speakers play (WASAPI loopback), analyses it into five bands and
/// publishes at most 30 frames a second. A signal-bus producer: it captures only while someone
/// subscribes, and stopping releases the audio device at once.
/// </summary>
public sealed class LoopbackBandsProducer(ILogger<LoopbackBandsProducer> logger) : ISignalProducer<AudioBands>
{
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(33);

    private readonly Lock _gate = new();
    private WasapiRecorder? _capture;
    private BandAnalyzer? _analyzer;
    private ISignalSink<AudioBands>? _sink;
    private DateTime _lastPublish;
    private float[] _mono = [];

    public string Name => "audio.loopback";

    public void Start(ISignalSink<AudioBands> sink)
    {
        _sink = sink;

        // Opening the device can take tens of milliseconds; keep Start quick.
        _ = Task.Run(() =>
        {
            lock (_gate)
            {
                if (_capture is not null || _sink is null)
                {
                    return;
                }

                try
                {
                    // Loopback on the default render device = what the speakers play.
                    var capture = new WasapiRecorderBuilder().WithLoopbackCapture().WithSharedMode().Build();
                    _analyzer = new BandAnalyzer(capture.WaveFormat.SampleRate);
                    capture.DataAvailable += (buffer, _, _, _) => OnData(buffer);
                    capture.RecordingStopped += (_, e) =>
                    {
                        if (e.Exception is not null)
                        {
                            logger.LogWarning(e.Exception, "Audio capture stopped");
                        }
                    };
                    capture.StartRecording();
                    _capture = capture;
                    logger.LogDebug("Audio capture started ({Rate} Hz, {Channels} ch)", capture.WaveFormat.SampleRate, capture.WaveFormat.Channels);
                }
                catch (COMException ex)
                {
                    logger.LogWarning(ex, "Audio capture unavailable");
                }
            }
        });
    }

    public void Stop()
    {
        lock (_gate)
        {
            _sink = null;
            if (_capture is { } capture)
            {
                try
                {
                    capture.StopRecording();
                }
                catch (COMException ex)
                {
                    logger.LogDebug(ex, "Audio capture stop failed");
                }

                capture.Dispose();
                _capture = null;
                logger.LogDebug("Audio capture stopped");
            }
        }
    }

    private void OnData(ReadOnlySpan<byte> buffer)
    {
        var capture = _capture;
        var analyzer = _analyzer;
        var sink = _sink;
        if (capture is null || analyzer is null || sink is null || buffer.Length == 0)
        {
            return;
        }

        // Shared-mode loopback delivers 32-bit float; mix channels down to mono.
        var format = capture.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.IeeeFloat && format.Encoding != WaveFormatEncoding.Extensible)
        {
            return;
        }

        var channels = Math.Max(1, format.Channels);
        var floats = MemoryMarshal.Cast<byte, float>(buffer);
        var frames = floats.Length / channels;
        if (_mono.Length < frames)
        {
            _mono = new float[frames];
        }

        for (var f = 0; f < frames; f++)
        {
            float sum = 0;
            for (var c = 0; c < channels; c++)
            {
                sum += floats[(f * channels) + c];
            }

            _mono[f] = sum / channels;
        }

        var now = DateTime.UtcNow;
        var elapsed = _lastPublish == default ? 0.01 : Math.Min(0.1, (now - _lastPublish).TotalSeconds);
        analyzer.Add(_mono.AsSpan(0, frames), elapsed);
        if (now - _lastPublish >= FrameInterval)
        {
            _lastPublish = now;
            sink.Publish(new AudioBands([.. analyzer.Levels]));
        }
    }
}
