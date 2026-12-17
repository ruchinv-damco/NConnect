using System.Net;
using System.ComponentModel.DataAnnotations;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;
using NConnect.Shared.Enums;
namespace NConnect.Api.Functions;

public class AuthFunctions
{
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    [Function("Register")]
    public async Task<HttpResponseData> Register([HttpTrigger(AuthorizationLevel.Anonymous,"post",Route="auth/register")] HttpRequestData req)
        => await Message(req,HttpStatusCode.Gone,"Sign in with an email verification code to create your account. Password registration and invite codes are no longer supported.");

    [Function("Login")]
    public async Task<HttpResponseData> Login([HttpTrigger(AuthorizationLevel.Anonymous,"post",Route="auth/login")] HttpRequestData req)
        => await Message(req,HttpStatusCode.Gone,"Use email verification to sign in.");
    private static async Task<HttpResponseData> Message(HttpRequestData req,HttpStatusCode code,string text){var res=req.CreateResponse(code);await res.WriteStringAsync(text);return res;}
}
