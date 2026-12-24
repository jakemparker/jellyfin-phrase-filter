using System.Security.Claims;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Plugin.PhraseFilter.Playback;

/// <summary>
/// When a filtered profile asks how to play a movie that contains a phrase, makes Jellyfin answer with a stream
/// whose audio is re-encoded, because the original file cannot be muted.
/// </summary>
public sealed class PlaybackInfoFilter(
    ILibraryManager libraryManager,
    IMediaSourceManager mediaSourceManager,
    PhraseScanner scanner) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!await NeedsMutingAsync(context).ConfigureAwait(false))
        {
            await next().ConfigureAwait(false);
            return;
        }

        // The GET form of this request has no such options, and ignores them.
        context.ActionArguments["enableDirectPlay"] = false;
        context.ActionArguments["enableTranscoding"] = true;
        context.ActionArguments["allowAudioStreamCopy"] = false;

        var executed = await next().ConfigureAwait(false);
        if ((executed.Result as ObjectResult)?.Value is PlaybackInfoResponse response)
        {
            foreach (var source in response.MediaSources)
            {
                source.SupportsDirectPlay = false;
                source.SupportsDirectStream = false;
            }
        }
    }

    private async Task<bool> NeedsMutingAsync(ActionExecutingContext context)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor { ControllerName: "MediaInfo", ActionName: "GetPostedPlaybackInfo" or "GetPlaybackInfo" }
            || !Guid.TryParse(context.HttpContext.User.FindFirstValue("Jellyfin-UserId"), out var userId)
            || !PhraseScanner.IsFiltered(userId)
            || !context.ActionArguments.TryGetValue("itemId", out var itemArgument)
            || itemArgument is not Guid itemId
            || libraryManager.GetItemById(itemId) is not { } item)
        {
            return false;
        }

        // Every version of the movie is checked, because the app may pick any of them.
        foreach (var source in mediaSourceManager.GetStaticMediaSources(item, false))
        {
            var scan = await scanner.ScanAsync(item, source, context.HttpContext.RequestAborted).ConfigureAwait(false);
            if (scan.Hits.Count > 0)
            {
                return true;
            }
        }

        return false;
    }
}
