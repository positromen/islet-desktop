namespace Islet.App.Shell;

/// <summary>App-level actions that the tray, windows and commands share. Implemented by <see cref="App"/>.</summary>
public interface IShell
{
    void ShowSettings();

    void ToggleIsland();

    void ToggleIslandVisible();

    bool IsIslandVisible { get; }

    Task QuitAsync();

    bool IsHudVisible { get; }

    void ToggleHud();

    /// <summary>Developer menu: throws on the UI thread to prove the crash handler.</summary>
    void CrashNow();
}
