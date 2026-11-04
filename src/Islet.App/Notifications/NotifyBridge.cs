using System.Text.Json;
using Islet.Core.Activities;
using Islet.Core.Ipc;
using Islet.Core.Notifications;
using Islet.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Islet.App.Notifications;

/// <summary>
/// ACT-11: posts the banners scripts send with <c>isletctl notify</c>. The pipe has already checked
/// the install token. A script's text is shown, never logged: it may hold anything.
/// </summary>
public sealed class NotifyBridge(IActivityEngine activities, ISettingsService settings, ILogger<NotifyBridge> logger)
{
    private long _sequence;

    public IpcResponse Handle(IpcRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        NotifyMessage? message;
        try
        {
            message = JsonSerializer.Deserialize(request.Payload, NotifyJsonContext.Default.NotifyMessage);
        }
        catch (JsonException)
        {
            return new IpcResponse(false, null, "That isn't a notify message.");
        }

        if (message is null)
        {
            return new IpcResponse(false, null, "That isn't a notify message.");
        }

        var notifications = settings.Current.Notifications.Normalized();
        var template = notifications.Template(message.Template);
        if (message.Template is not null && template is null)
        {
            return new IpcResponse(false, null, $"No template called \"{NotifyCommand.Clip(message.Template, 40)}\". Add it in Settings > Notifications.");
        }

        if (NotifyBanner.For(message, template, Interlocked.Increment(ref _sequence)) is not { } banner)
        {
            return new IpcResponse(false, null, "The banner needs a title.");
        }

        // The gate behind IActivityEngine applies the owner's rules and plays the sound.
        activities.Post(banner);

        logger.LogInformation("Banner request from a script ({Priority}{Template}); the owner's rules decide if it shows", banner.Priority, template is null ? string.Empty : ", template");
        return new IpcResponse(true, null, null);
    }
}
