using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.JSInterop;
using NConnect.Shared.DTOs;

namespace NConnect.Client.Services;

public class AuthService(HttpClient http, IJSRuntime js)
{
    private const string TokenKey = "nconnect_token";
    private const string UserKey = "nconnect_user";

    public AuthResponse? CurrentUser { get; private set; }
    public event Action? OnChange;

    public async Task InitializeAsync()
    {
        var token = await js.InvokeAsync<string?>("localStorage.getItem", TokenKey);
        var userJson = await js.InvokeAsync<string?>("localStorage.getItem", UserKey);

        if (!string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(userJson))
        {
            CurrentUser = System.Text.Json.JsonSerializer.Deserialize<AuthResponse>(userJson);
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            OnChange?.Invoke();
        }
    }

    public async Task<(bool Success, string? Error)> LoginAsync(LoginRequest req)
    {
        var res = await http.PostAsJsonAsync("api/auth/login", req);
        if (!res.IsSuccessStatusCode)
            return (false, "Invalid email or password.");

        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>();
        if (auth is null) return (false, "Unexpected response.");

        await SetSessionAsync(auth);
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> RegisterAsync(RegisterRequest req)
    {
        var res = await http.PostAsJsonAsync("api/auth/register", req);
        if (!res.IsSuccessStatusCode)
            return (false, await res.Content.ReadAsStringAsync());

        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>();
        if (auth is null) return (false, "Unexpected response.");

        await SetSessionAsync(auth);
        return (true, null);
    }

    public async Task LogoutAsync()
    {
        CurrentUser = null;
        http.DefaultRequestHeaders.Authorization = null;
        await js.InvokeVoidAsync("localStorage.removeItem", TokenKey);
        await js.InvokeVoidAsync("localStorage.removeItem", UserKey);
        OnChange?.Invoke();
    }

    private async Task SetSessionAsync(AuthResponse auth)
    {
        CurrentUser = auth;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        await js.InvokeVoidAsync("localStorage.setItem", TokenKey, auth.Token);
        await js.InvokeVoidAsync("localStorage.setItem", UserKey, System.Text.Json.JsonSerializer.Serialize(auth));
        OnChange?.Invoke();
    }
}
