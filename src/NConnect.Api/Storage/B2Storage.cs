using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace NConnect.Api.Storage;

// Private Native API access. Credentials and B2 authorization tokens never reach the browser.
public sealed class B2Storage(IConfiguration config, HttpClient http)
{
    public bool Enabled => config["B2:Environment"] == new Security.EnvironmentPolicy(config).Name && config["B2:FreeCapsConfirmed"] == "true" &&
        !string.IsNullOrWhiteSpace(config["B2:KeyId"]) && !string.IsNullOrWhiteSpace(config["B2:ApplicationKey"]) &&
        !string.IsNullOrWhiteSpace(config["B2:BucketId"]);

    private static Uri TrustedUrl(string url)
    {
        var uri = new Uri(url);
        if (uri.Scheme != "https" || !(uri.Host.EndsWith(".backblazeb2.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".backblaze.com", StringComparison.OrdinalIgnoreCase)))
            throw new HttpRequestException("Unexpected storage endpoint.");
        return uri;
    }
    private async Task<(string Api, string Download, string Token)> Authorize()
    {
        if (!Enabled) throw new InvalidOperationException("Storage is not configured.");
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.backblazeb2.com/b2api/v2/b2_authorize_account");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{config["B2:KeyId"]}:{config["B2:ApplicationKey"]}")));
        using var response = await http.SendAsync(request); response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()); var root = json.RootElement;
        var api = root.GetProperty("apiUrl").GetString()!; var download = root.GetProperty("downloadUrl").GetString()!;
        TrustedUrl(api); TrustedUrl(download);
        var token = root.GetProperty("authorizationToken").GetString()!;
        using var buckets = await Call(api, token, "b2_list_buckets", new { accountId = root.GetProperty("accountId").GetString(), bucketId = config["B2:BucketId"] });
        if (!buckets.RootElement.GetProperty("buckets").EnumerateArray().Any(b =>
            b.GetProperty("bucketId").GetString() == config["B2:BucketId"] && b.GetProperty("bucketType").GetString() == "allPrivate"))
            throw new HttpRequestException("Storage requires a private bucket.");
        return (api, download, token);
    }
    private async Task<JsonDocument> Call(string api, string token, string method, object data)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TrustedUrl($"{api}/b2api/v2/{method}"));
        request.Headers.TryAddWithoutValidation("Authorization", token); request.Content = JsonContent.Create(data);
        using var response = await http.SendAsync(request); response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }
    public async Task<(string Id, string Name)> Upload(Guid id, string kind, string contentType, byte[] bytes)
    {
        var auth = await Authorize();
        using var upload = await Call(auth.Api, auth.Token, "b2_get_upload_url", new { bucketId = config["B2:BucketId"] });
        var name = $"nconnect/{kind}/{id:N}";
        using var request = new HttpRequestMessage(HttpMethod.Post, TrustedUrl(upload.RootElement.GetProperty("uploadUrl").GetString()!));
        request.Headers.TryAddWithoutValidation("Authorization", upload.RootElement.GetProperty("authorizationToken").GetString());
        request.Headers.Add("X-Bz-File-Name", Uri.EscapeDataString(name));
        request.Headers.Add("X-Bz-Content-Sha1", Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant());
        request.Content = new ByteArrayContent(bytes); request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var response = await http.SendAsync(request); response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("fileId").GetString()!, name);
    }
    public async Task<byte[]> Download(string fileId, long expectedSize)
    {
        var auth = await Authorize();
        using var request = new HttpRequestMessage(HttpMethod.Get, TrustedUrl($"{auth.Download}/b2api/v2/b2_download_file_by_id?fileId={Uri.EscapeDataString(fileId)}"));
        request.Headers.TryAddWithoutValidation("Authorization", auth.Token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead); response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(); using var output = new MemoryStream();
        var buffer = new byte[8192]; int read;
        while ((read = await stream.ReadAsync(buffer)) > 0) { if (output.Length + read > expectedSize) throw new HttpRequestException("Unexpected file size."); await output.WriteAsync(buffer.AsMemory(0, read)); }
        return output.ToArray();
    }
    public async Task Delete(string fileId, string name)
    {
        var auth = await Authorize();
        using var result = await Call(auth.Api, auth.Token, "b2_delete_file_version", new { fileId, fileName = name });
    }
}
