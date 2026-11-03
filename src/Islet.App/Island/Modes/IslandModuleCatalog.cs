using Islet.App.Motion;
using Islet.App.Music;
using Islet.Core.Island;

namespace Islet.App.Island.Modes;

/// <summary>Every island mode Islet knows. Real modes replace placeholders milestone by milestone.</summary>
public sealed class IslandModuleCatalog(MusicService music, RenderLoop renderLoop)
{
    public IReadOnlyList<IslandModuleRegistration> Registrations =>
    [
        new("music", 1, () => new MusicModule(music, renderLoop)),
        .. PlaceholderModule.Registrations.Where(r => r.Id != "music"),
    ];
}
