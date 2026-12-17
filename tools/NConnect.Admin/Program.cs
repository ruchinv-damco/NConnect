using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NConnect.Api.Data;
using NConnect.Api.Data.Entities;
using NConnect.Api.Functions;
using NConnect.Shared.Enums;

// Trusted, local-only bootstrap; no web endpoint or signup field can grant Admin.
if(args.Length!=4||args[0]!="--email"||args[2]!="--reason"||string.IsNullOrWhiteSpace(args[3])){Console.Error.WriteLine("Run from the repository root: dotnet run --project tools/NConnect.Admin -- --email user@example.com --reason 'Initial administrator authorized by owner'");return 2;}
var email=AuthFunctions.NormalizeEmail(args[1]);
var settings=Path.GetFullPath("src/NConnect.Api/local.settings.json");
if(!File.Exists(settings)){Console.Error.WriteLine("Local API settings were not found. Run from the repository root.");return 2;}
using var json=JsonDocument.Parse(await File.ReadAllTextAsync(settings));
var connection=json.RootElement.GetProperty("Values").GetProperty("ConnectionStrings__DefaultConnection").GetString()!;
var builder=new SqlConnectionStringBuilder(connection);
if(!builder.DataSource.StartsWith("(localdb)",StringComparison.OrdinalIgnoreCase)&&builder.DataSource is not ("localhost" or ".")){Console.Error.WriteLine("This bootstrap tool accepts local development databases only. Remote grants require your separately authorized database administration process.");return 2;}
await using var db=new NConnectDbContext(new DbContextOptionsBuilder<NConnectDbContext>().UseSqlServer(connection).Options);
await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
var admins=await db.Users.FromSqlRaw("SELECT * FROM Users WITH (UPDLOCK,HOLDLOCK) WHERE IsAdmin = 1").ToListAsync();
var user=admins.FirstOrDefault(u=>u.Email==email)??await db.Users.FromSqlInterpolated($"SELECT * FROM Users WITH (UPDLOCK,HOLDLOCK) WHERE NormalizedEmail = {email}").SingleOrDefaultAsync();
if(user is null){Console.Error.WriteLine("The named account does not exist locally. Register it in the app first, then run this command again. No account or password was created.");return 3;}
if(user.IsAdmin&&user.AccountStatus==AccountStatus.Active){Console.WriteLine("The named account is already an active administrator. No changes made.");return 0;}
if(admins.Any(u=>u.AccountStatus==AccountStatus.Active)){Console.Error.WriteLine("An active administrator already exists. Bootstrap will not grant additional administrator roles.");return 4;}
var before=UserAdministrationFunctions.Snapshot(user);
user.IsAdmin=true;user.AccountStatus=AccountStatus.Active;user.SessionVersion++;user.Revision++;
db.AdminAudits.Add(new AdminAudit{ActorId=user.UserId,UserId=user.UserId,Action="Initial admin provisioned",Reason=args[3],Before=before,After=UserAdministrationFunctions.Snapshot(user)});
await db.SaveChangesAsync();await tx.CommitAsync();Console.WriteLine("Initial administrator granted to "+email+". Sign out and log in again.");return 0;
