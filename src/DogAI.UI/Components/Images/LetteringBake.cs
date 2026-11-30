using DogAI.Core.Images;
using Microsoft.JSInterop;

namespace DogAI.UI.Components.Images;

/// <summary>
/// A picture with its lettering baked in (M34 step 4), made in the page by lettering.js <c>bake</c>: the same drawing as
/// on screen, at the picture's own size. In memory only: the bytes go to a file the owner saves or into an export.
/// </summary>
public static class LetteringBake
{
    public static async Task<byte[]> BakeAsync(IJSRuntime js, byte[] webp, Lettering layer, string type, double? quality = null)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", "./_content/DogAI.UI/js/lettering.js");
        return await module.InvokeAsync<byte[]>("bake", "data:image/webp;base64," + Convert.ToBase64String(webp),
            LetteringEdit.PageJson(layer), type, quality);
    }
}
