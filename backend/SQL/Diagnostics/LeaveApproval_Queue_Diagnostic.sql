-- ============================================================================
-- GroupProject Database - Leave Approval Queue Diagnostic & Test Script
-- Script: backend/SQL/LeaveApproval_Queue_Diagnostic.sql
-- Description: Analyzes why a leave request may not be appearing in the approval queue.
--              Inspects request status, self-approval exclusion, department links,
--              and approval levels for a given login user.
-- ============================================================================

USE [GroupProject];
GO

SET NOCOUNT ON;

PRINT '======================================================================';
PRINT 'LEAVE APPROVAL QUEUE DIAGNOSTIC REPORT';
PRINT '======================================================================';
PRINT '';

-- 1. Inspect Current User (Change @TestLoginID to test different users)
DECLARE @TestLoginID NVARCHAR(100) = N'admin'; -- Or your acting login ID

DECLARE @CallerEmployeeID INT = NULL, @CallerEmpName NVARCHAR(200) = NULL;
SELECT TOP 1 
    @CallerEmployeeID = e.[EmployeeID],
    @CallerEmpName    = ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], ''))
FROM [dbo].[GP_Employees] e
WHERE e.[LoginID] = @TestLoginID AND e.[IsActive] = 1;

PRINT '>>> Testing with LoginID: ' + @TestLoginID;
PRINT '    Resolved EmployeeID: ' + ISNULL(CAST(@CallerEmployeeID AS NVARCHAR(10)), N'NONE (No linked employee)');
PRINT '    Employee Name:       ' + ISNULL(@CallerEmpName, N'N/A');
PRINT '';

-- 2. Inspect All Active Leave Requests in Database
PRINT '----------------------------------------------------------------------';
PRINT 'ALL LEAVE REQUESTS IN GP_LeaveRequests';
PRINT '----------------------------------------------------------------------';
SELECT 
    r.[LeaveRequestID],
    r.[RequestNumber],
    r.[EmployeeID],
    e.[EmployeeNumber],
    ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [RequesterName],
    e.[LoginID] AS [RequesterLoginID],
    e.[DepartmentID],
    d.[DepartmentName],
    r.[LeaveTypeID],
    lt.[LeaveTypeName],
    r.[StartDate],
    r.[EndDate],
    r.[RequestedDays],
    r.[RequestStatus],
    r.[CurrentApprovalLevel],
    r.[SubmittedDate],
    r.[IsActive],
    -- Diagnostic reasons why it might not show in Manager/HR Queue:
    CASE 
        WHEN r.[IsActive] = 0 THEN N'BLOCKED: Record IsActive = 0'
        WHEN UPPER(r.[RequestStatus]) = N'DRAFT' THEN N'NOT SUBMITTED: Request is in DRAFT status (must click Submit)'
        WHEN (@CallerEmployeeID IS NOT NULL AND r.[EmployeeID] = @CallerEmployeeID) 
             OR (e.[LoginID] IS NOT NULL AND UPPER(e.[LoginID]) = UPPER(@TestLoginID))
             THEN N'EXCLUDED BY RULE: Universal Self-Approval Exclusion (User cannot approve their own request)'
        WHEN UPPER(r.[RequestStatus]) IN (N'PENDING_MANAGER', N'PENDING') THEN N'VISIBLE IN: Manager Approval Queue (Level 1)'
        WHEN UPPER(r.[RequestStatus]) = N'PENDING_HR' THEN N'VISIBLE IN: HR Final Approval Queue (Level 2)'
        WHEN UPPER(r.[RequestStatus]) IN (N'APPROVED', N'REJECTED', N'RETURNED', N'CANCELLED') THEN N'CLOSED: Status is ' + r.[RequestStatus]
        ELSE N'UNKNOWN STATUS: ' + r.[RequestStatus]
    END AS [DiagnosticAssessment]
FROM [dbo].[GP_LeaveRequests] r
LEFT JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
LEFT JOIN [dbo].[GP_LeaveTypes] lt ON r.[LeaveTypeID] = lt.[LeaveTypeID]
ORDER BY r.[LeaveRequestID] DESC;
GO

PRINT '';
PRINT '----------------------------------------------------------------------';
PRINT 'EXPLANATION OF THE 3 MOST COMMON REASONS FOR EMPTY APPROVAL QUEUE:';
PRINT '----------------------------------------------------------------------';
PRINT '1. SELF-APPROVAL EXCLUSION (Mandatory Security Rule):';
PRINT '   An employee cannot approve their own leave request.';
PRINT '   If you submitted a leave request using the same account (Nimal Perera / admin),';
PRINT '   that request is strictly hidden from your approval queue to prevent self-approval.';
PRINT '   -> SOLUTION: Log in with a separate employee account to submit leave,';
PRINT '      then log in as System Administrator to approve it.';
PRINT '';
PRINT '2. DRAFT STATUS (Not yet submitted):';
PRINT '   If the request was saved using "Save as Draft", it is in DRAFT status.';
PRINT '   Drafts do not enter the approval workflow until the employee clicks "Submit".';
PRINT '';
PRINT '3. PENDING HR QUEUE (Level 2):';
PRINT '   If the request is for a Department Head or an employee without a manager,';
PRINT '   it bypassed Level 1 and went directly to "PENDING_HR".';
PRINT '   Click the "HR Final Approval Queue" tab in the UI to see it!';
PRINT '======================================================================';
GO
