using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Security;
using NConnect.Shared.DTOs;
using NConnect.Shared.Enums;

static class AdminChecks
{
    public static async Task Run(HttpClient anonymous, HttpClient admin, HttpClient regular, NConnectDbContext db,
        Func<User?, HttpClient> client, JwtTokenService jwt, Action<bool,string> check)
    {
        const string password = "RegistrationCheck!2027";
        check((await regular.GetAsync("management/users")).StatusCode == HttpStatusCode.Forbidden, "Regular users cannot list accounts");
        check((await regular.GetAsync("management/audit")).StatusCode == HttpStatusCode.Forbidden, "Audit history is admin-only");
        check((await anonymous.GetAsync("management/users")).StatusCode == HttpStatusCode.Unauthorized, "Anonymous admin access rejected");
        check((await anonymous.PostAsJsonAsync("auth/register",new {email="real@checks.invalid"})).StatusCode==HttpStatusCode.Gone,"Unverified signup retired");
        var otpLimits=new AuthThrottle(db);
        for(var i=0;i<10;i++)await otpLimits.Allow("otp","limit@example.invalid");
        check(!await otpLimits.Allow("otp","limit@example.invalid"),"OTP initiation is rate limited");
        const string route="management/registration-policy";
        var policy=(await admin.GetFromJsonAsync<RegistrationPolicyDto>(route))!;
        check(!policy.RequireAdminApproval,"Activation defaults to automatic");
        var accounts=new OtpAccounts(db,jwt);
        var identity=new VerifiedIdentity("issuer","test","test@checks.invalid");
        var test=(await accounts.SignIn(identity))!;
        check(test.Token.Length>0 && !test.IsAdmin && test.ProfileRequired,"Verified signup activates with profile setup");
        check((await accounts.SignIn(identity))!.UserId==test.UserId,"Repeated verification reuses account");
        check(await accounts.SignIn(identity with {Subject="another"})==null,"Different identity cannot claim linked email");
        var change=new RegistrationPolicyUpdate(true,policy.Revision,"Review registrations");
        check((await regular.PutAsJsonAsync(route,change)).StatusCode==HttpStatusCode.Forbidden,"Only administrators change signup policy");
        check((await admin.PutAsJsonAsync(route,change)).IsSuccessStatusCode,"Enable optional approval");
        check((await admin.PutAsJsonAsync(route,change)).StatusCode==HttpStatusCode.Conflict,"Stale policy rejected");
        var waiting=new VerifiedIdentity("issuer","waiting","real@checks.invalid");
        var held=(await accounts.SignIn(waiting))!;
        check(held.ApprovalRequired && held.Token=="" && !held.IsAdmin,"Pending verification gets no token");
        var pending=await db.Users.SingleAsync(x=>x.Email==waiting.Email);
        db.ChangeTracker.Clear();
        using var legacyLogin = await anonymous.PostAsJsonAsync("auth/login",new LoginRequest{Email="legacy@checks.invalid",Password=password});
        check(legacyLogin.StatusCode==HttpStatusCode.Gone, "Password login rejected even with valid legacy credentials");
        var legacy = await db.Users.AsNoTracking().SingleAsync(x=>x.NormalizedEmail=="legacy@checks.invalid");
        string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
        var legacyHeader=B64(System.Text.Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var legacyPayload=B64(JsonSerializer.SerializeToUtf8Bytes(new{sub=legacy.UserId.ToString(),email=legacy.Email,name=legacy.FullName,admin=false,exp=DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()}));
        using var hmac=new System.Security.Cryptography.HMACSHA256(System.Text.Encoding.UTF8.GetBytes("isolated-test-secret-for-career-checks-only"));
        using var legacyClient=new HttpClient(new BufferedRequests()){BaseAddress=anonymous.BaseAddress};
        legacyClient.DefaultRequestHeaders.Add("X-NConnect-Authorization","Bearer "+legacyHeader+"."+legacyPayload+"."+B64(hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(legacyHeader+"."+legacyPayload))));
        check((await legacyClient.GetAsync("careers/jobs")).IsSuccessStatusCode,"Existing tokens without session-version claim remain valid for unchanged active users");
        var users = (await admin.GetFromJsonAsync<List<AdminUserDto>>("management/users?status=Pending"))!;
        check(users.Count==1 && users[0].UserId==pending.UserId && users[0].RegistrationSource=="EmailOTP", "Admin sees pending real signup");
        var raw = await admin.GetStringAsync("management/users");
        check(!raw.Contains("password",StringComparison.OrdinalIgnoreCase) && !raw.Contains("token",StringComparison.OrdinalIgnoreCase), "Directory excludes credentials");
        var u=users[0];
        AdminUserUpdate Update(AccountStatus status,string reason,int? revision=null)=>new(){FullName=u.FullName,ContactNumber=u.ContactNumber,
            Location=u.Location,ProfessionalHeadline=u.ProfessionalHeadline,Skills=u.Skills,TotalExperienceYears=u.TotalExperienceYears,
            AccountStatus=status,Reason=reason,Revision=revision??u.Revision};
        check((await regular.PutAsJsonAsync($"management/users/{u.UserId}",Update(AccountStatus.Active,"Unauthorized"))).StatusCode==HttpStatusCode.Forbidden,"Regular user cannot approve accounts");
        check((await admin.PutAsJsonAsync($"management/users/{u.UserId}",Update(AccountStatus.Active,""))).StatusCode==HttpStatusCode.BadRequest,"Admin changes require a reason");
        check((await admin.PutAsJsonAsync($"management/users/{u.UserId}",Update(AccountStatus.Active,"Identity checked"))).IsSuccessStatusCode,"Admin approves real account");
        var approved=(await accounts.SignIn(waiting))!;
        check( approved.Token.Length>0,"Approved real account can log in");
        using var signedIn=new HttpClient(new BufferedRequests()){BaseAddress=anonymous.BaseAddress};
        signedIn.DefaultRequestHeaders.Add("X-NConnect-Authorization","Bearer "+approved.Token);
        check((await signedIn.GetAsync("careers/jobs")).IsSuccessStatusCode,"Approved session can use the app");
        check((await admin.PutAsJsonAsync($"management/users/{u.UserId}",Update(AccountStatus.Disabled,"Stale edit"))).StatusCode==HttpStatusCode.Conflict,"Stale admin edits are rejected");
        u=(await admin.GetFromJsonAsync<List<AdminUserDto>>("management/users?q=real%40checks.invalid"))!.Single();
        check((await admin.PutAsJsonAsync($"management/users/{u.UserId}",Update(AccountStatus.Disabled,"Account reported invalid"))).IsSuccessStatusCode,"Admin can disable account");
        check((await signedIn.GetAsync("careers/jobs")).StatusCode==HttpStatusCode.Unauthorized,"Disabling revokes an already issued session");
        db.ChangeTracker.Clear();
        check(await accounts.SignIn(waiting)==null,"Disabled account cannot log in");
        u=(await admin.GetFromJsonAsync<List<AdminUserDto>>("management/users?q=real%40checks.invalid"))!.Single();
        await admin.PutAsJsonAsync($"management/users/{u.UserId}",Update(AccountStatus.Active,"Identity rechecked"));
        check((await signedIn.GetAsync("careers/jobs")).StatusCode==HttpStatusCode.Unauthorized,"Reactivation does not restore revoked tokens");
        var history=(await admin.GetFromJsonAsync<List<AdminAuditDto>>($"management/audit?userId={u.UserId}"))!;
        check(history.Count==3 && history.All(a=>a.Before.Length>0 && a.After.Length>0 && a.Reason.Length>0),"Every successful admin edit has a before/after audit record");
        check(history.All(a=>!a.Before.Contains("PasswordHash")&&!a.After.Contains("PasswordHash")),"Audit never contains password hashes");
        var administrator=(await admin.GetFromJsonAsync<List<AdminUserDto>>("management/users"))!.Single(x=>x.IsAdmin);
        var disableLast=new AdminUserUpdate{FullName=administrator.FullName,Location=administrator.Location,
            ProfessionalHeadline=administrator.ProfessionalHeadline,Skills=administrator.Skills,AccountStatus=AccountStatus.Disabled,
            Revision=administrator.Revision,Reason="Last admin guard check"};
        check((await admin.PutAsJsonAsync($"management/users/{administrator.UserId}",disableLast)).StatusCode==HttpStatusCode.Conflict,"Last active administrator cannot be disabled");
        var pendingUser=await db.Users.AsNoTracking().SingleAsync(x=>x.UserId==pending.UserId);
        pendingUser.AccountStatus=AccountStatus.Pending;
        using var forgedStatus=client(pendingUser); // A correctly signed token still must pass live DB status.
        await db.Users.Where(x=>x.UserId==pending.UserId).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.AccountStatus,AccountStatus.Pending));
        check((await forgedStatus.GetAsync("careers/jobs")).StatusCode==HttpStatusCode.Unauthorized,"Live status check rejects signed pending-user tokens");
        using var spoofAdmin=client(new User{UserId=test.UserId,Email=test.Email,FullName=test.FullName,IsAdmin=true});
        check((await spoofAdmin.GetAsync("management/users")).StatusCode==HttpStatusCode.Forbidden,"Admin token claim cannot override database role");
        using var invalid=new HttpClient(new BufferedRequests()){BaseAddress=anonymous.BaseAddress};invalid.DefaultRequestHeaders.Add("X-NConnect-Authorization","Bearer malformed.token.value");
        check((await invalid.GetAsync("management/users")).StatusCode==HttpStatusCode.Unauthorized,"Malformed tokens return unauthorized");
        for(var i=0;i<10;i++)await anonymous.PostAsJsonAsync("auth/login",new LoginRequest{Email="unknown@checks.invalid",Password="wrong-password"});
        using var throttled=await anonymous.PostAsJsonAsync("auth/login",new LoginRequest{Email="unknown@checks.invalid",Password="wrong-password"});
        check(throttled.StatusCode==HttpStatusCode.Gone,"Repeated password login cannot issue a session");
        db.ChangeTracker.Clear();
        var owner=await db.Users.SingleAsync(x=>x.IsAdmin);
        var linked=await accounts.SignIn(new VerifiedIdentity("issuer","admin",owner.Email));
        check(linked!.IsAdmin && owner.UserId==linked.UserId && owner.SessionVersion==1,"Admin identity preserved and previous session revoked");
    }
}
