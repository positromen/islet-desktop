using global::Windows.Win32;
using global::Windows.Win32.System.Power;

namespace Islet.Platform.Power;

/// <summary>
/// TLS-19: SetThreadExecutionState with ES_CONTINUOUS, so the request lasts until changed. It
/// belongs to the calling thread; Islet calls it on the UI thread, which lives as long as the app
/// (and Windows drops the request if Islet exits).
/// </summary>
public static class KeepAwake
{
    /// <summary>Keeps the PC from sleeping (and the screen on when <paramref name="display"/>).</summary>
    public static bool On(bool display) =>
        PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS | EXECUTION_STATE.ES_SYSTEM_REQUIRED | (display ? EXECUTION_STATE.ES_DISPLAY_REQUIRED : 0)) != 0;

    public static bool Off() => PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS) != 0;
}
