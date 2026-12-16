using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.JSInterop;
using NConnect.Shared.DTOs;

namespace NConnect.Client.Services;

public class AuthService(HttpClient http, IJSRuntime js)
{
    private const string TokenKey = "nconnect_token";
    private const string UserKey = "nconnect_user";
    private const string AuthHeader = "X-NConnect-Authorization";

    public AuthResponse? CurrentUser { get; private set; }
    public event Action? OnChange;

    public async Task InitializeAsync()
    {
        CurrentUser = null;
        http.DefaultRequestHeaders.Authorization = null;
        http.DefaultRequestHeaders.Remove(AuthHeader);
        try
        {
            var token = await js.InvokeAsync<string?>("localStorage.getItem", TokenKey);
            var userJson = await js.InvokeAsync<string?>("localStorage.getItem", UserKey);

            if (!string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(userJson))
            {
                var user = System.Text.Json.JsonSerializer.Deserialize<AuthResponse>(userJson);
                if (user is not null && user.UserId != Guid.Empty && !string.IsNullOrWhiteSpace(user.Email))
                {
                    SetAuthHeader(token);
                    CurrentUser = user;
                }
            }
        }
        catch (System.Text.Json.JsonException) { }
        catch (FormatException) { }
        catch (JSException) { }

        if (CurrentUser is null)
        {
            try
            {
                await js.InvokeVoidAsync("localStorage.removeItem", TokenKey);
                await js.InvokeVoidAsync("localStorage.removeItem", UserKey);
            }
            catch (JSException) { /* Storage may be unavailable; allow signed-out startup. */ }
        }
        OnChange?.Invoke();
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
        using var res = await http.PostAsJsonAsync("api/auth/register", req);
        if (!res.IsSuccessStatusCode)
            return (false, res.StatusCode switch
            {
                System.Net.HttpStatusCode.Forbidden => "Invalid community invite code.",
                System.Net.HttpStatusCode.Conflict => "An account with this email already exists. Please log in.",
                System.Net.HttpStatusCode.BadRequest => "Please check your registration details and try again.",
                _ => "Unable to create your account right now. Please try again later."
            });

        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>();
        if (auth is null) return (false, "Unexpected response.");

        await SetSessionAsync(auth);
        return (true, null);
    }

    public async Task LogoutAsync()
    {
        CurrentUser = null;
        http.DefaultRequestHeaders.Authorization = null;
        http.DefaultRequestHeaders.Remove(AuthHeader);
        await js.InvokeVoidAsync("localStorage.removeItem", TokenKey);
        await js.InvokeVoidAsync("localStorage.removeItem", UserKey);
        OnChange?.Invoke();
    }

    private async Task SetSessionAsync(AuthResponse auth)
    {
        CurrentUser = auth;
        SetAuthHeader(auth.Token);
        await js.InvokeVoidAsync("localStorage.setItem", TokenKey, auth.Token);
        await js.InvokeVoidAsync("localStorage.setItem", UserKey, System.Text.Json.JsonSerializer.Serialize(auth));
        OnChange?.Invoke();
    }

    private void SetAuthHeader(string token)
    {
        var value = new AuthenticationHeaderValue("Bearer", token).ToString();
        http.DefaultRequestHeaders.Remove(AuthHeader);
        http.DefaultRequestHeaders.Add(AuthHeader, value);
    }
}
