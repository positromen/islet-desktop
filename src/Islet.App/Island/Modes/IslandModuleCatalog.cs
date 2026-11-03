using Islet.App.Motion;
using Islet.App.Music;
using Islet.Core.Island;

namespace Islet.App.Island.Modes;

/// <summary>Every island mode Islet knows. Real modes replace placeholders milestone by milestone.</summary>
public sealed class IslandModuleCatalog(MusicService music, RenderLoop renderLoop, Agents.AgentHub agents, ControlsServices controls)
{
    public IReadOnlyList<IslandModuleRegistration> Registrations =>
    [
        new("music", 1, () => new MusicModule(music, renderLoop)),
        new("agents", 2, () => new AgentsModule(agents)),
        new("controls", 3, () => new ControlsModule(controls)),
        .. PlaceholderModule.Registrations.Where(r => r.Id is not ("music" or "controls")),
    ];
}
