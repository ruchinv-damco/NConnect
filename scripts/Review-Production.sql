-- Default is inventory only. Run after the VerifiedEmail migration.
-- For a reviewed copy, set both values only after checking the backup.
DECLARE @ApprovedPlan varchar(64) = NULL, @BackupVerified bit = 0;
SET XACT_ABORT ON;
SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRANSACTION;
DECLARE @Instance uniqueidentifier, @Environment nvarchar(50);
SELECT @Instance=InstanceId,@Environment=Name FROM EnvironmentStamps WHERE Id=1;
SELECT DB_NAME() AS DatabaseName,@Instance AS DatabaseId,@Environment AS Environment;
DECLARE @Owner nvarchar(200)='ruchinvincent@gmail.com';
SELECT UserId,Email,IsAdmin,AccountStatus FROM Users WHERE IsAdmin=1 OR NormalizedEmail=@Owner;

-- Only synthetic addresses qualify. A historical invite alone never proves that a user is fictional.
SELECT UserId,NormalizedEmail INTO #Candidates FROM Users
WHERE NormalizedEmail LIKE '%@example.invalid' AND IsAdmin=0 AND NormalizedEmail<>@Owner
AND ExternalSubject IS NULL AND EmailVerifiedAt IS NULL;
SELECT * FROM #Candidates;
SELECT UserId,Email,RegistrationSource FROM Users WHERE RegistrationSource='Test'
AND UserId NOT IN (SELECT UserId FROM #Candidates);
SELECT JobId,UserId,JobTitle INTO #Jobs FROM JobOpenings WHERE UserId IN (SELECT UserId FROM #Candidates);
SELECT PostId,UserId,ProfessionalHeadline INTO #Posts FROM JobSeekerPosts WHERE UserId IN (SELECT UserId FROM #Candidates);
SELECT * FROM #Jobs;
SELECT * FROM #Posts;
SELECT JobId,JobTitle,UserId FROM JobOpenings WHERE JobTitle LIKE '[[]Demo]%' AND JobId NOT IN (SELECT JobId FROM #Jobs);
SELECT PostId,ProfessionalHeadline,UserId FROM JobSeekerPosts WHERE ProfessionalHeadline LIKE '[[]Demo]%' AND PostId NOT IN (SELECT PostId FROM #Posts);

DECLARE @Plan varchar(64)=CONVERT(varchar(64),HASHBYTES('SHA2_256',CONCAT(
    CAST(@Instance AS nvarchar(36)),DB_NAME(),
    (SELECT * FROM #Candidates ORDER BY UserId FOR JSON PATH),
    (SELECT * FROM #Jobs ORDER BY JobId FOR JSON PATH),
    (SELECT * FROM #Posts ORDER BY PostId FOR JSON PATH))),2);
SELECT @Plan AS PlanHash;
IF @ApprovedPlan IS NULL
BEGIN
    ROLLBACK;
    RETURN;
END;
IF ISNULL(@BackupVerified,0)<>1 OR @Instance IS NULL OR @Environment IS NULL OR @Environment<>'Production' OR @ApprovedPlan<>@Plan
    THROW 51000,'Check backup, production stamp and reviewed plan.',1;
IF NOT EXISTS (SELECT 1 FROM Users WHERE NormalizedEmail=@Owner AND IsAdmin=1 AND AccountStatus=1)
    THROW 51001,'Active owner admin missing. No changes allowed.',1;
IF EXISTS (SELECT 1 FROM #Jobs WHERE JobTitle NOT LIKE '[[]Demo]%')
OR EXISTS (SELECT 1 FROM #Posts WHERE ProfessionalHeadline NOT LIKE '[[]Demo]%')
OR EXISTS (SELECT 1 FROM StoredMedia WHERE UserId IN (SELECT UserId FROM #Candidates))
OR EXISTS (SELECT 1 FROM Reports WHERE ReporterUserId IN (SELECT UserId FROM #Candidates)
    OR TargetId IN (SELECT JobId FROM #Jobs UNION SELECT PostId FROM #Posts))
OR EXISTS (SELECT 1 FROM JobApplications WHERE JobId IN (SELECT JobId FROM #Jobs) OR UserId IN (SELECT UserId FROM #Candidates))
OR EXISTS (SELECT 1 FROM UserJobStates WHERE JobId IN (SELECT JobId FROM #Jobs) OR UserId IN (SELECT UserId FROM #Candidates))
    THROW 51002,'Review linked records, files or unmarked posts before cleanup.',1;
-- Foreign keys cascade only the inspected demo jobs and seeker posts. Retain admin audit history.
DELETE FROM Users WHERE UserId IN (SELECT UserId FROM #Candidates) AND IsAdmin=0 AND NormalizedEmail<>@Owner;
SELECT @@ROWCOUNT AS SyntheticUsersRemoved;
COMMIT;
