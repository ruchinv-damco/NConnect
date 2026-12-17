using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;

namespace NConnect.Api.Security;

public class AuthThrottle(NConnectDbContext db)
{
    public async Task<bool> Allow(string action, string normalizedEmail)
    {

        var duration = TimeSpan.FromMinutes(15);
        var emailKey = action + ":email:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var allowed = true;
            foreach (var (key, limit) in new[] { (action + ":global", 300), (emailKey, 10) })
            {
                var row = await db.AuthAttemptWindows.FromSqlInterpolated($"SELECT * FROM AuthAttemptWindows WITH (UPDLOCK,HOLDLOCK) WHERE [Key] = {key}").SingleOrDefaultAsync();
                var now = DateTime.UtcNow;
                if (row is null) { row = new AuthAttemptWindow { Key = key, StartedAt = now }; db.Add(row); }
                if (now - row.StartedAt >= duration) { row.StartedAt = now; row.Count = 0; }
                if (row.Count >= limit) { allowed = false; break; }
                row.Count++;
            }
            await db.SaveChangesAsync(); await tx.CommitAsync(); return allowed;
        });
    }
}
