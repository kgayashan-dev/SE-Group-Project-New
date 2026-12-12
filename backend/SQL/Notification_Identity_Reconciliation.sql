-- ============================================================================
-- Notification Identity Reconciliation Script
-- Deterministically maps notification rows stored under usernames or legacy IDs
-- to their canonical active GP_Users.LoginID.
-- ============================================================================
SET NOCOUNT ON;

PRINT '================================================================';
PRINT 'Starting Notification Identity Reconciliation...';
PRINT '================================================================';

-- 1. Identify rows where LoginID matches a UserName in GP_Users but NOT a LoginID
DECLARE @UserNameMatchedCount INT = 0;
DECLARE @AmbiguousUserNameCount INT = 0;
DECLARE @UpdatedCount INT = 0;
DECLARE @QuarantinedCount INT = 0;

-- Temporary table to hold deterministic mapping
IF OBJECT_ID('tempdb..#DeterministicUserMapping') IS NOT NULL
    DROP TABLE #DeterministicUserMapping;

CREATE TABLE #DeterministicUserMapping (
    UserName NVARCHAR(100) NOT NULL PRIMARY KEY,
    CanonicalLoginID NVARCHAR(50) NOT NULL
);

-- Populate with usernames that map to EXACTLY ONE active user in GP_Users
INSERT INTO #DeterministicUserMapping (UserName, CanonicalLoginID)
SELECT u.UserName, MIN(u.LoginID) AS CanonicalLoginID
FROM dbo.GP_Users u
WHERE u.IsActive = 1
GROUP BY u.UserName
HAVING COUNT(*) = 1;

-- 2. Update GP_Notifications where LoginID matches a deterministic UserName
UPDATE n
SET n.LoginID = m.CanonicalLoginID
FROM dbo.GP_Notifications n
JOIN #DeterministicUserMapping m ON n.LoginID = m.UserName
WHERE NOT EXISTS (SELECT 1 FROM dbo.GP_Users u WHERE u.LoginID = n.LoginID);

SET @UpdatedCount = @@ROWCOUNT;
PRINT '  + Reconciled notifications mapped from UserName to canonical LoginID: ' + CAST(@UpdatedCount AS NVARCHAR(10));

-- 3. Check for any remaining notifications whose LoginID matches an ambiguous UserName (>1 active users)
SELECT @AmbiguousUserNameCount = COUNT(*)
FROM dbo.GP_Notifications n
WHERE EXISTS (
    SELECT 1 FROM dbo.GP_Users u
    WHERE u.UserName = n.LoginID AND u.IsActive = 1
    GROUP BY u.UserName
    HAVING COUNT(*) > 1
)
AND NOT EXISTS (SELECT 1 FROM dbo.GP_Users u2 WHERE u2.LoginID = n.LoginID);

IF @AmbiguousUserNameCount > 0
BEGIN
    PRINT '  ! WARNING: Found ' + CAST(@AmbiguousUserNameCount AS NVARCHAR(10)) + ' notifications with ambiguous username mappings. Quarantining (IsActive = 0).';
    UPDATE n
    SET n.IsActive = 0
    FROM dbo.GP_Notifications n
    WHERE EXISTS (
        SELECT 1 FROM dbo.GP_Users u
        WHERE u.UserName = n.LoginID AND u.IsActive = 1
        GROUP BY u.UserName
        HAVING COUNT(*) > 1
    )
    AND NOT EXISTS (SELECT 1 FROM dbo.GP_Users u2 WHERE u2.LoginID = n.LoginID);
END

-- 4. Check for orphaned notifications that match neither LoginID nor UserName in GP_Users
-- (e.g., stale test artifacts from previous test runs)
SELECT @QuarantinedCount = COUNT(*)
FROM dbo.GP_Notifications n
WHERE NOT EXISTS (SELECT 1 FROM dbo.GP_Users u WHERE u.LoginID = n.LoginID)
  AND NOT EXISTS (SELECT 1 FROM dbo.GP_Users u WHERE u.UserName = n.LoginID)
  AND n.IsActive = 1;

IF @QuarantinedCount > 0
BEGIN
    PRINT '  ! Quarantining ' + CAST(@QuarantinedCount AS NVARCHAR(10)) + ' orphaned active notifications without corresponding user.';
    UPDATE n
    SET n.IsActive = 0
    FROM dbo.GP_Notifications n
    WHERE NOT EXISTS (SELECT 1 FROM dbo.GP_Users u WHERE u.LoginID = n.LoginID)
      AND NOT EXISTS (SELECT 1 FROM dbo.GP_Users u WHERE u.UserName = n.LoginID)
      AND n.IsActive = 1;
END

PRINT '================================================================';
PRINT 'Notification Identity Reconciliation Completed.';
PRINT '================================================================';
GO
