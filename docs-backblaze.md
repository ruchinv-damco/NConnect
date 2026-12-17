# Backblaze B2 media setup

The app stores photo/resume bytes in a **private, dedicated B2 bucket**. SQL holds file IDs and application references. No credentials or provider tokens are sent to the browser. Existing resumes saved as external links are not downloaded by the server; users must upload a PDF before applying.

## Configure without enabling paid usage

1. Create a Backblaze B2 account and a private (`allPrivate`) bucket used only by NConnect. Keep the account without a payment method if supported for your account. Do not enable paid add-ons.
2. In **Caps & Alerts**, set every available daily spending cap (storage, downloads, transactions) to **$0**, and enable email alerts. Confirm the caps in the provider console before enabling uploads. Provider caps can take time to apply; app limits do not replace them.
3. Create a bucket-restricted application key with `listBuckets`, `readFiles`, `writeFiles`, and `deleteFiles` capabilities. Keep it server-side only.
4. Add these keys to the API's ignored `local.settings.json` `Values` section, or the hosting environment's API application settings:

```json
"B2__KeyId": "your-key-id",
"B2__ApplicationKey": "your-application-key",
"B2__BucketId": "your-private-bucket-id",
"B2__Environment": "Development",
"B2__FreeCapsConfirmed": "true"
```

Never put these settings in the Client project or commit real values. Leave `FreeCapsConfirmed` false until the dedicated bucket and provider caps are verified. Restart the API after configuration. Uploads and downloads fail closed when configuration is missing; the app does not create resources or turn on billing automatically.

Use two private buckets, for example `nconnect-test-<unique suffix>` and `nconnect-production-<unique suffix>`. Create a separate application key restricted to each bucket. The local API must use only the test bucket with `B2__Environment=Development`. Azure production must use only the production bucket with `B2__Environment=Production`. This value must match `App__Environment` or file storage remains disabled. Configure server settings independently, never copy the production key into local settings. Leave bucket encryption at the included default and avoid replication, Object Lock, or other optional features for this setup. Set a lifecycle rule to delete hidden previous versions so replacement files do not accumulate indefinitely.

For a strict no-charge setup, keep the dedicated B2 account without a billing method and set every available daily spending cap to $0 before uploading files. Caps are account-wide, so test and production share the provider allowance even though their files and keys are isolated. If either reaches a cap, transfers may stop in both environments. Provider terms can change. Stop transfers and review the configuration if the free allowance changes. The app does not add a billing method or automatically upgrade a plan.

Leave Event Notifications disabled. Backblaze does not provide spending caps for Class D operations, which include outbound event notifications. The app uses only file upload, download, list and delete operations. Allow up to ten minutes for provider cap changes to take effect before running a live upload test.

## Built-in conservative limits

- PDF resume: 2 MiB maximum, checked on client and server, with PDF signature validation.
- Photos: JPG/PNG/WebP source up to 5 MiB, resized in the browser to 256 × 256, converted to JPEG; server accepts at most 200 KiB with JPEG signature validation.
- All uploads combined: 1,000,000,000 bytes **lifetime** and 100 upload reservations per UTC day, shared across users and API instances. Failed uploads count. Old/deleted bytes are never subtracted automatically, so orphaned versions cannot silently bypass the budget.
- All downloads combined: 50,000,000 bytes per UTC calendar month, reserved before contacting B2. Failed downloads count. This is a conservative app limit, **not a claim that 50 MB is always free**: B2's download allowance depends on average stored data. Provider-side $0 caps are essential and may stop downloads sooner.
- Limits are enforced in SQL transactions with a shared locked budget row, not process memory.

Limits intentionally stop operations rather than automatically spending. Existing Azure hosting/database/API usage is separate. No free provider guarantees unlimited availability; B2 does not use Supabase Free's inactive-week project pause. See [B2 pricing](https://www.backblaze.com/cloud-storage/pricing) and [caps documentation](https://www.backblaze.com/docs/cloud-storage-create-and-manage-caps-and-alerts).

## Lifecycle and access

Photos are visible only to signed-in app users. Resumes can be downloaded by their owner or by a recruiter owning a job with an active application referencing that resume. Cancellation revokes that recruiter's access through that application. Previously downloaded copies cannot be revoked.

Applications retain the submitted resume version. Replacing/removing a profile resume preserves versions referenced by active applications. Unreferenced previous profile files are deleted from B2 on replacement/removal; a failed provider deletion remains counted in the lifetime budget. Old inactive application files and failed-upload orphans may require an administrator to reconcile the dedicated bucket. Never reset the lifetime budget without reconciling **all file versions** in B2 first.

Applicant lists refresh when opening Hiring and every 20 seconds while that tab is open. Cancellations remove the applicant; private recruiter notes are retained for a possible reapplication. Notes and card colors are saved to SQL per user, not public or browser-only.

## Database and local validation

Stop the local API before rebuilding. Run the additive `CareerWorkflows` migration from `src/NConnect.Api` using the local EF tool. Back up the database first for a nonlocal environment. No production migration/deployment is performed by this change.

```powershell
../../.local/tools/dotnet-ef.exe database update
```

Then start the API and frontend as documented in the repository README. Confirm profile upload, apply/cancel, applicant refresh, and private downloads against your configured B2 account. Without B2 credentials, the UI explains that storage is not configured and rejects uploads without contacting B2.

## Automated checks

Run `dotnet run --project tests/NConnect.Checks`. The suite uses mocked B2 HTTP responses plus a uniquely named temporary LocalDB database and a separate local Functions host on port 7073. It deletes only its own database afterward. Set `NCONNECT_FUNC_PATH` if Core Tools lives at a different location. No B2 account or live cloud writes are used.
