#requires -Version 7.0
<#
.SYNOPSIS
Sets up local development services and creates fictional NConnect users and posts.
.EXAMPLE
./scripts/Seed-DemoData.ps1 -Target Local
.EXAMPLE
./scripts/Seed-DemoData.ps1 -Target Azure
.NOTES
Run one seed process at a time. Existing accounts and posts are never updated.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Local', 'Azure')]
    [string] $Target,
    [uri] $ApiBaseUrl,
    [string] $InviteCode = 'NCONNECT-2026'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$ApiBaseUrl) {
    $ApiBaseUrl = if ($Target -eq 'Local') { 'http://localhost:7071/api/' }
        else { 'https://black-forest-09f209c00.3.azurestaticapps.net/api/' }
}
if (($Target -eq 'Local' -and !$ApiBaseUrl.IsLoopback) -or
    ($Target -eq 'Azure' -and ($ApiBaseUrl.Scheme -ne 'https' -or $ApiBaseUrl.IsLoopback))) {
    throw 'Local requires a loopback API URL; Azure requires a remote HTTPS API URL.'
}
$api = $ApiBaseUrl.AbsoluteUri.TrimEnd('/')
$localSetup = $null
if ($Target -eq 'Local') {
    $localSetup = & "$PSScriptRoot/Initialize-LocalDemo.ps1" -ApiBaseUrl $ApiBaseUrl
}

function Invoke-DemoApi {
    param([string] $Method, [string] $Path, [hashtable] $Headers = @{}, $Body)
    $request = @{ Uri = "$api/$Path"; Method = $Method; Headers = $Headers;
        SkipHttpErrorCheck = $true; TimeoutSec = 30 }
    if ($null -ne $Body) {
        $request.ContentType = 'application/json'
        $request.Body = ConvertTo-Json $Body -Depth 8
    }
    $response = Invoke-WebRequest @request
    $content = $response.Content
    if ($content -is [byte[]]) { $content = [Text.Encoding]::UTF8.GetString($content) }
    $data = if ($response.StatusCode -in 200, 201 -and $content) { ConvertFrom-Json $content }
    [pscustomobject]@{ Status = [int]$response.StatusCode; Data = $data }
}

$users = @(
    @{ Name='Demo Recruiter'; Email='recruiter.demo@example.invalid'; Location='New Delhi'; Headline='Community Talent Partner'; Skills='Recruitment, .NET, Azure'; Password='LocalDemo!2026' },
    @{ Name='Demo Backend Engineer'; Email='backend.demo@example.invalid'; Location='New Delhi'; Headline='Senior .NET Engineer'; Skills='C#, .NET, SQL, Azure'; Password='LocalDemo!2026' },
    @{ Name='Demo Frontend Engineer'; Email='frontend.demo@example.invalid'; Location='Bengaluru'; Headline='React and TypeScript Developer'; Skills='React, TypeScript, CSS'; Password='LocalDemo!2026' },
    @{ Name='Demo QA Engineer'; Email='qa.demo@example.invalid'; Location='Pune'; Headline='QA Automation Engineer'; Skills='Playwright, Selenium, API Testing'; Password='LocalDemo!2026' },
    @{ Name='Local Signup Test'; Email='codex.signup.20261216@example.invalid'; Location='Test City'; Headline='Registration test account'; Skills='.NET, SQL'; Password='LocalTest!20261216' }
)
$jobs = @(
    @('Senior .NET Engineer','Demo Northstar Systems','New Delhi',2,'C#, .NET, SQL, Azure',1),
    @('React Frontend Developer','Demo Pixel Works','Bengaluru',1,'React, TypeScript, CSS',1),
    @('QA Automation Engineer','Demo Quality Labs','Pune',3,'Playwright, Selenium, API Testing',1),
    @('Azure DevOps Engineer','Demo Cloud Harbour','Hyderabad',1,'Azure, Docker, Terraform, CI/CD',2),
    @('Data Analyst','Demo Insight Studio','Mumbai',2,'SQL, Python, Power BI',1),
    @('Part-time UX Designer','Demo Design Collective','Chennai',1,'Figma, UX Research, Prototyping',3)
)
$seekers = @(
    @('Senior .NET Engineer available for backend roles',1,'New Delhi',2,'C#, .NET, SQL, Azure',12,1),
    @('React Developer seeking remote opportunities',2,'Bengaluru',1,'React, TypeScript, CSS',5,2),
    @('QA Automation Specialist open to office roles',3,'Pune',3,'Playwright, Selenium, API Testing',7,1),
    @('Backend Consultant available for contracts',1,'New Delhi',1,'ASP.NET Core, SQL, Microservices',12,3)
)
$sessions = @{}
$createdUsers = 0; $createdJobs = 0; $createdSeekers = 0; $skippedPosts = 0
Write-Host "Seeding $Target via $api"
foreach ($user in $users) {
    $credentials = @{ email=$user.Email; password=$user.Password }
    $login = Invoke-DemoApi -Method POST -Path 'auth/login' -Body $credentials
    if ($login.Status -eq 401) {
        $registration = Invoke-DemoApi -Method POST -Path 'auth/register' -Body @{
            fullName=$user.Name; email=$user.Email; password=$user.Password;
            location=$user.Location; professionalHeadline=$user.Headline;
            totalExperienceYears=5; skills=$user.Skills; inviteCode=$InviteCode
        }
        if ($registration.Status -eq 409) {
            throw "Account $($user.Email) exists with different credentials. No password was changed."
        }
        if ($registration.Status -notin 200, 201) {
            throw "Registration failed for $($user.Email): HTTP $($registration.Status)."
        }
        $createdUsers++
        $login = Invoke-DemoApi -Method POST -Path 'auth/login' -Body $credentials
    }
    if ($login.Status -ne 200) { throw "Login failed for $($user.Email): HTTP $($login.Status)." }
    $sessions[$user.Email] = @{
        UserId=$login.Data.userId
        Headers=@{ 'X-NConnect-Authorization'="Bearer $($login.Data.token)" }
    }
    Write-Host "Verified user: $($user.Email)"
}

function Find-DemoPost {
    param([string] $Type, [string] $Title, [string] $Company, $Session)
    $result = Invoke-DemoApi -Method GET -Path "feed?type=$Type&q=$([uri]::EscapeDataString($Title))" -Headers $Session.Headers
    if ($result.Status -ne 200) { throw "Duplicate check failed: HTTP $($result.Status)." }
    $items = @($result.Data | Where-Object { $null -ne $_ })
    # The API caps each post type at 50. Never infer absence from a truncated result.
    if ($items.Count -ge 50) { throw "Duplicate check for '$Title' may be truncated; seed stopped safely." }
    $matches = @($items | Where-Object {
        $_.title -eq $Title -and $_.userId -eq $Session.UserId -and
        ($Type -ne 'job' -or $_.subtitle -eq $Company)
    })
    if ($matches.Count -gt 1) { throw "Existing duplicates found for '$Title'; no posts were removed." }
    return $matches.Count -eq 1
}

foreach ($job in $jobs) {
    $title = '[Demo] ' + $job[0]
    $session = $sessions[$users[0].Email]
    if (Find-DemoPost -Type job -Title $title -Company $job[1] -Session $session) {
        $skippedPosts++; continue
    }
    $result = Invoke-DemoApi -Method POST -Path jobs -Headers $session.Headers -Body @{
        jobTitle=$title; companyName=$job[1]; location=$job[2]; workArrangement=$job[3];
        requiredSkills=$job[4]; employmentType=$job[5]; experienceRequired='3-7 years';
        salaryRange='Demo: negotiable';
        description="Fictional demo opening for a $($job[0]). Collaborate with a small team, improve delivery quality, and build practical solutions. For testing search and filters only.";
        applicationInstructions='Demo only. No real vacancy; do not send applications.'
    }
    if ($result.Status -ne 201) { throw "Creating '$title' failed: HTTP $($result.Status). Rerun to resume safely." }
    $createdJobs++
}
foreach ($seeker in $seekers) {
    $title = '[Demo] ' + $seeker[0]
    $session = $sessions[$users[$seeker[1]].Email]
    if (Find-DemoPost -Type seeker -Title $title -Session $session) { $skippedPosts++; continue }
    $result = Invoke-DemoApi -Method POST -Path seekers -Headers $session.Headers -Body @{
        professionalHeadline=$title; location=$seeker[2]; preferredWorkArrangement=$seeker[3];
        skills=$seeker[4]; experienceYears=$seeker[5]; availabilityStatus=$seeker[6];
        preferredEmploymentType=1;
        introduction='Fictional demo profile for exploring the community feed, location search, technical skills, and work preferences.';
        contactPreferences='Demo record; no real candidate contact.'
    }
    if ($result.Status -ne 201) { throw "Creating '$title' failed: HTTP $($result.Status). Rerun to resume safely." }
    $createdSeekers++
}
# Verify every expected post, including ownership, after the run.
foreach ($job in $jobs) {
    if (!(Find-DemoPost -Type job -Title ('[Demo] '+$job[0]) -Company $job[1] -Session $sessions[$users[0].Email])) { throw 'Job verification failed.' }
}
foreach ($seeker in $seekers) {
    if (!(Find-DemoPost -Type seeker -Title ('[Demo] '+$seeker[0]) -Session $sessions[$users[$seeker[1]].Email])) { throw 'Seeker verification failed.' }
}
[pscustomobject]@{
    Target=$Target; UsersCreated=$createdUsers; UsersReused=($users.Count-$createdUsers);
    JobsCreated=$createdJobs; SeekersCreated=$createdSeekers; PostsSkipped=$skippedPosts;
    PostsVerified=($jobs.Count+$seekers.Count)
}
if ($null -ne $localSetup) { $localSetup }
