using System.Net.Http.Json;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using NConnect.Shared.DTOs;
namespace NConnect.Client.Services;

public sealed class MediaClient(HttpClient http, IJSRuntime js) : IAsyncDisposable
{
    private readonly Dictionary<Guid, string> photos = [];
    public UserProfileDto? Profile { get; private set; }
    public event Action? Changed;
    public async Task Refresh()
    {
        Profile = await http.GetFromJsonAsync<UserProfileDto>("api/profile/me");
        Changed?.Invoke();
    }
    public async Task<string?> Photo(Guid? id)
    {
        if (id is null) return null;
        if (photos.TryGetValue(id.Value, out var url)) return url;
        using var response = await http.GetAsync($"api/media/{id}");
        if (!response.IsSuccessStatusCode) return null;
        var bytes = await response.Content.ReadAsByteArrayAsync();
        url = "data:image/jpeg;base64," + Convert.ToBase64String(bytes); photos[id.Value] = url; return url;
    }
    public async Task Upload(string kind, IBrowserFile file)
    {
        byte[] bytes;
        var type = "application/pdf";
        if (kind == "photo")
        {
            if (!new[] { "image/jpeg", "image/png", "image/webp" }.Contains(file.ContentType) || file.Size > 5 * 1024 * 1024) throw new InvalidOperationException("Choose a JPG, PNG or WebP up to 5 MB.");
            var image = await file.RequestImageFileAsync("image/jpeg", 256, 256);
            await using var stream = image.OpenReadStream(204800); using var output = new MemoryStream(); await stream.CopyToAsync(output); bytes = output.ToArray(); type = "image/jpeg";
        }
        else
        {
            if (file.ContentType != "application/pdf" || file.Size > 2097152) throw new InvalidOperationException("Choose a PDF up to 2 MB.");
            await using var stream = file.OpenReadStream(2097152); using var output = new MemoryStream(); await stream.CopyToAsync(output); bytes = output.ToArray();
        }
        using var content = new ByteArrayContent(bytes); content.Headers.ContentType = new MediaTypeHeaderValue(type);
        using var response = await http.PostAsync($"api/profile/media/{kind}", content); await Check(response); await Refresh();
    }
    public async Task Remove(string kind)
    { using var res = await http.DeleteAsync($"api/profile/media/{kind}"); await Check(res); await Refresh(); }
    public async Task Download(Guid id)
    {
        using var res = await http.GetAsync($"api/media/{id}"); await Check(res);
        await js.InvokeVoidAsync("nconnect.download", Convert.ToBase64String(await res.Content.ReadAsByteArrayAsync()), "resume.pdf", "application/pdf");
    }
    public static async Task Check(HttpResponseMessage response)
    { if (!response.IsSuccessStatusCode) throw new InvalidOperationException((await response.Content.ReadAsStringAsync()) is { Length: > 0 and < 500 } s ? s : "Unable to save. Please retry."); }
    public ValueTask DisposeAsync() { photos.Clear(); return ValueTask.CompletedTask; }
}
