using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Shared.DTOs;
using NConnect.Shared.Enums;

namespace NConnect.Api.Security;

public sealed class OtpAccounts(NConnectDbContext db, JwtTokenService jwt)
{
    public async Task<AuthResponse?> SignIn(VerifiedIdentity identity)
    {
        var email = identity.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.ExternalIssuer == identity.Issuer && u.ExternalSubject == identity.Subject);
        if(user != null && (user.NormalizedEmail != email || user.ExternalSubject != identity.Subject || user.ExternalIssuer != identity.Issuer)) return null;
        if(user == null)
        {
            user = await db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == email);
            if(user == null)
            {
                var policy = await db.RegistrationPolicies.AsNoTracking().SingleAsync(x => x.Id==1);
                user = new User { Email=email, FullName=email.Split('@')[0], RegistrationSource="EmailOTP",
                    AccountStatus=policy.RequireAdminApproval ? AccountStatus.Pending : AccountStatus.Active };
                db.Users.Add(user);
            }
            else
            {
                if(user.ExternalSubject!=null || user.ExternalIssuer!=null || user.NormalizedEmail!=email || user.AccountStatus==AccountStatus.Disabled) return null;
                user.PasswordHash="";
                user.SessionVersion++;
                user.Revision++;
            }
            user.ExternalIssuer=identity.Issuer;
            user.ExternalSubject=identity.Subject;
            user.EmailVerifiedAt=DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        if(user.AccountStatus==AccountStatus.Pending) return new AuthResponse { ApprovalRequired=true };
        if(user.AccountStatus!=AccountStatus.Active) return null;
        return new AuthResponse { UserId=user.UserId, Email=user.Email, FullName=user.FullName, IsAdmin=user.IsAdmin,
            ProfileRequired=string.IsNullOrWhiteSpace(user.Location), Token=jwt.GenerateToken(user) };
    }
}
