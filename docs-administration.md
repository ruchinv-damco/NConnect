# Verified email and administrator operations

## Sign-in

Sign in or join uses the same Microsoft-hosted email one-time passcode flow. The API checks the returned signed identity, tenant, audience, expiration and nonce. Only the verified provider email determines the account. Sign-in attempts expire after ten minutes and can be redeemed once. Each channel allows ten starts per normalized email and 300 overall per 15 minutes. Microsoft also controls code delivery and verification. These limits cannot enforce one person per mailbox.

A new account becomes active after verification. Under **Admin → New accounts**, enter an audit reason and choose **Require admin approval** to hold future registrations. Changing this setting leaves existing pending, disabled and active accounts unchanged. A first verified sign-in to an existing email binds that identity, retires its password and revokes prior sessions. A conflicting provider identity is refused. Preserve the tenant and application registration when rotating secrets.

## Configure each environment separately

1. Create a Microsoft Entra External ID **external tenant**. Follow [Microsoft’s email OTP guidance](https://learn.microsoft.com/en-us/entra/external-id/customers/concept-authentication-methods-customers). Use separate customer tenants or dedicated app registrations and flows for testing and production. Register a confidential **Web** app. Set its redirect URL to the exact site origin followed by /auth/callback. For local HTTPS use https://localhost:52594/auth/callback.
2. Associate the app with a sign-up and sign-in flow using **Email one-time passcode** only. Disable other providers. Configure the ID token to include email. Verify that only OTP-verified customer identities can use this application, including any imported identities. A missing email claim blocks access. Because the provider may omit email_verified, enable EmailOtpOnlyConfirmed only after verifying these restrictions. Test with an external mailbox before rollout.
3. Supply the following settings on the API server only. Use the hosting secret store. Never put the client secret or connection string in Blazor assets or source control.

| Setting | Value |
|---|---|
| App__Environment | Development on LocalDB, Staging on a separate hosted test site, Production on the live site |
| ConnectionStrings__DefaultConnection | Dedicated SQL database and credentials for that environment |
| App__DatabaseId | Required when hosted or in production. Use InstanceId from EnvironmentStamps for this database |
| Jwt__Secret | Unique high-entropy signing key per environment, at least 32 characters |
| Entra__Environment | Same as App__Environment |
| Entra__TenantId, Entra__ClientId | Tenant GUID and application GUID |
| Entra__Subdomain | Tenant prefix before .ciamlogin.com |
| Entra__ClientSecret | Web app secret value |
| Entra__RedirectUris | Exact registered callback URLs for this environment, separated by semicolons |
| Entra__EmailOtpOnlyConfirmed | true after checking tenant restrictions |
| B2__Environment | Same as App__Environment. Use separate private buckets and bucket-scoped keys. See [storage setup](docs-backblaze.md) |

4. Back up SQL before migration. During maintenance apply migrations through VerifiedEmail. The default stamp is NonProduction. Record the server, database and generated identifier with the query below. For production only, a database administrator must mark that verified instance Production before enabling traffic. Never promote a local demo database. Give the runtime account read-only access to the stamp. Rotate the instance ID on database clones.

```sql
SELECT @@SERVERNAME, DB_NAME(), Id, InstanceId, Name FROM EnvironmentStamps;
-- On the verified production database only, substitute its reviewed GUID.
-- UPDATE EnvironmentStamps SET Name='Production' WHERE Id=1 AND InstanceId='<reviewed GUID>' AND Name='NonProduction';
```

5. Confirm /api/auth/config reports the intended environment, OTP enabled and local password disabled on hosted sites. Verify a real code delivery, a fresh account, and the owner's existing admin login before cutover. Hosted sign-in is unavailable without Entra settings. No custom email domain is needed.

## Test isolation and cleanup

All environments use email OTP. Password login returns HTTP 410 and the local password fixture endpoint has been removed. Existing synthetic accounts remain stored for reference and cannot sign in using passwords. Use real mailboxes to test authentication. Pull requests build without deploying to the production site. Run dotnet run --project tests/NConnect.Checks for disposable LocalDB tests and locally signed verification fixtures.

Run [the SQL inventory](scripts/Review-Production.sql) unchanged first. It rolls back by default. Confirm the active owner, review the server, database, synthetic accounts, job and seeker records, and verify a restorable backup. In a private copy only, set @ApprovedPlan to the reviewed hash and @BackupVerified to 1 to remove eligible synthetic records. The script refuses a changed plan, missing owner, nonproduction target, or dependencies that need review. It preserves administrators, audit history, verified identities and storage records. Review users tagged Test with real addresses, unmarked jobs, reports, applications, notes and any B2 files individually. An old registration code alone does not establish that an account is disposable.

## Admin workflow

An active administrator sees **Admin** in the application header. Open `/admin` to search/filter users, review pending accounts, edit names/contact numbers/location/headline/skills/experience, and set Pending, Active, or Disabled. Choose Active and enter the identity-check reason to approve a real account. Verify the person's identity outside the app before approving: approval is not automatic email ownership verification and does not guarantee one person per account.

Every saved admin change requires a reason and records actor, target, timestamp, and before/after values in the audit trail. Passwords/hashes, tokens, private job notes, and resumes are not exposed by this editor or audit snapshot. Login emails are read-only, and the web API cannot grant admin roles. Concurrent/stale editor saves return a conflict instead of overwriting a newer version. The last active administrator cannot be disabled.

Admin changes revoke the target's existing sessions, including after reactivation. All authenticated API calls check the user's live SQL status, role, and session version; the role in an older token cannot grant access. After an admin edits their own account, they must log in again.

## Initial administrator

The owner authorized `ruchinvincent@gmail.com` as the initial admin. The account must already exist in the target database; the tool creates no account/password and has no public bootstrap endpoint.

From the repository root, after applying the `UserAdministration` migration:

```powershell
dotnet run --project tools/NConnect.Admin -- --email 'ruchinvincent@gmail.com' --reason 'Initial administrator authorized by application owner'
```

This tool reads the ignored local API settings, accepts a local development database only, grants the named existing account Admin/Active, invalidates old sessions, and writes an audit record. It is idempotent for an already active named admin and refuses to grant a different account when an active admin already exists. Remote/production grants require a separately authorized database administration operation; no remote grant or deployment is performed by these changes.
