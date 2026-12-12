-- ============================================================================
-- Notification_Seed_Data.sql
-- Seeds default Notification Types and Templates for all system modules:
-- Leave, Attendance, Shifts, Payroll, Reports, and Security.
-- Idempotent, safe to rerun.
-- ============================================================================

SET NOCOUNT ON;

PRINT '====================================================================';
PRINT 'Seeding Notification Types and Templates';
PRINT '====================================================================';

-- ----------------------------------------------------------------------------
-- 1. Helper Procedure / Script for Seeding Types and Templates
-- ----------------------------------------------------------------------------
DECLARE @Types TABLE (
    [Code]        NVARCHAR(50),
    [Name]        NVARCHAR(150),
    [Module]      NVARCHAR(50),
    [Priority]    NVARCHAR(20),
    [IsMandatory] BIT,
    [Title]       NVARCHAR(300),
    [Message]     NVARCHAR(MAX),
    [ActionURL]   NVARCHAR(500)
);

INSERT INTO @Types ([Code], [Name], [Module], [Priority], [IsMandatory], [Title], [Message], [ActionURL]) VALUES
-- Leave Module
('LEAVE_SUBMITTED', N'Leave Approval Required', N'Leave', 'NORMAL', 0,
 N'Leave Approval Required',
 N'{{EmployeeName}} submitted a {{LeaveType}} request from {{StartDate}} to {{EndDate}}.',
 N'/main/leave/approvals'),

('LEAVE_APPROVED', N'Leave Request Approved', N'Leave', 'NORMAL', 1,
 N'Leave Request Approved',
 N'Your {{LeaveType}} request from {{StartDate}} to {{EndDate}} has been approved.',
 N'/main/leave/my-requests'),

('LEAVE_MANAGER_APPROVED', N'Leave Request Endorsed by Manager', N'Leave', 'NORMAL', 1,
 N'Leave Request Endorsed by Manager',
 N'Your {{LeaveType}} request from {{StartDate}} to {{EndDate}} has been endorsed by your manager and forwarded to HR for final review.',
 N'/main/leave/my-requests'),

('LEAVE_HR_PENDING', N'Leave Request Awaiting HR Final Review', N'Leave', 'NORMAL', 1,
 N'Leave Request Pending HR Final Review',
 N'{{EmployeeName}}''s {{LeaveType}} request from {{StartDate}} to {{EndDate}} was endorsed by their manager and is awaiting HR final approval.',
 N'/main/leave/hr-approvals'),

('LEAVE_RETURNED', N'Leave Request Returned for Correction', N'Leave', 'HIGH', 1,
 N'Leave Request Returned for Correction',
 N'Your {{LeaveType}} request from {{StartDate}} to {{EndDate}} was returned for correction. Reason: {{DecisionReason}}',
 N'/main/leave/my-requests'),

('LEAVE_REJECTED', N'Leave Request Rejected', N'Leave', 'HIGH', 1,
 N'Leave Request Rejected',
 N'Your {{LeaveType}} request from {{StartDate}} to {{EndDate}} was rejected. Reason: {{DecisionReason}}',
 N'/main/leave/my-requests'),

('LEAVE_CANCEL_REQUESTED', N'Leave Cancellation Requested', N'Leave', 'NORMAL', 0,
 N'Leave Cancellation Requested',
 N'{{EmployeeName}} requested cancellation of leave from {{StartDate}} to {{EndDate}}.',
 N'/main/leave/cancellation-approvals'),

('LEAVE_CANCELLED', N'Leave Request Cancelled', N'Leave', 'NORMAL', 1,
 N'Leave Request Cancelled',
 N'Your leave cancellation request for {{StartDate}} to {{EndDate}} has been confirmed.',
 N'/main/leave/my-requests'),

('LEAVE_BALANCE_ADJUSTED', N'Leave Balance Adjusted', N'Leave', 'LOW', 0,
 N'Leave Balance Adjusted',
 N'Your {{LeaveType}} balance has been adjusted by {{Days}} days.',
 N'/main/leave/balances'),

-- Attendance Module
('ATTENDANCE_CORRECTION_SUBMITTED', N'Attendance Correction Submitted', N'Attendance', 'NORMAL', 0,
 N'Attendance Correction Submitted',
 N'{{EmployeeName}} submitted attendance correction {{CorrectionRequestNumber}} for {{AttendanceDate}}.',
 N'/main/attendance/correction-approvals?requestId={{AttendanceCorrectionID}}'),

('ATTENDANCE_CORRECTION_APPROVED', N'Attendance Correction Approved', N'Attendance', 'NORMAL', 1,
 N'Attendance Correction Approved',
 N'Your attendance correction request {{CorrectionRequestNumber}} for {{AttendanceDate}} has been approved by HR.',
 N'/main/attendance/my-corrections?requestId={{AttendanceCorrectionID}}'),

('ATTENDANCE_CORRECTION_REJECTED', N'Attendance Correction Rejected', N'Attendance', 'HIGH', 1,
 N'Attendance Correction Rejected',
 N'Your attendance correction request {{CorrectionRequestNumber}} for {{AttendanceDate}} was rejected by HR. Reason: {{DecisionReason}}',
 N'/main/attendance/my-corrections?requestId={{AttendanceCorrectionID}}'),

('ATTENDANCE_CORRECTION_RETURNED', N'Attendance Correction Returned', N'Attendance', 'HIGH', 1,
 N'Attendance Correction Returned for Clarification',
 N'Your attendance correction request {{CorrectionRequestNumber}} for {{AttendanceDate}} was returned by HR. Reason: {{DecisionReason}}',
 N'/main/attendance/my-corrections?requestId={{AttendanceCorrectionID}}'),

('ATTENDANCE_EXCEPTION_FLAGGED', N'Attendance Exception Flagged', N'Attendance', 'HIGH', 0,
 N'Attendance Exception Detected',
 N'An attendance exception or missing punch was detected for {{EmployeeName}} on {{AttendanceDate}}.',
 N'/main/attendance/daily'),

-- Shift Module
('SHIFT_ASSIGNED', N'Work Shift Assigned', N'Shifts', 'NORMAL', 0,
 N'New Shift Assigned',
 N'You have been assigned to shift ''{{ShiftName}}'' ({{StartTime}} - {{EndTime}}) effective {{EffectiveDate}}.',
 N'/main/hr/shift-assignments'),

('SHIFT_CHANGED', N'Shift Schedule Updated', N'Shifts', 'HIGH', 1,
 N'Shift Schedule Updated',
 N'Your shift assignment has been updated to ''{{ShiftName}}'' ({{StartTime}} - {{EndTime}}) effective {{EffectiveDate}}.',
 N'/main/hr/shift-assignments'),

('SHIFT_CANCELLED', N'Shift Assignment Cancelled', N'Shifts', 'HIGH', 1,
 N'Shift Assignment Cancelled',
 N'Your shift assignment for ''{{ShiftName}}'' effective {{EffectiveDate}} has been cancelled.',
 N'/main/hr/shift-assignments'),

('SHIFT_REMINDER', N'Upcoming Shift Reminder', N'Shifts', 'LOW', 0,
 N'Upcoming Shift Reminder',
 N'Reminder: You are scheduled for ''{{ShiftName}}'' tomorrow at {{StartTime}}.',
 N'/main/hr/shift-assignments'),

-- Payroll Module
('PAYROLL_CALCULATED', N'Payroll Calculation Completed', N'Payroll', 'NORMAL', 0,
 N'Payroll Calculation Completed',
 N'Payroll calculation for {{PeriodName}} completed for {{EmployeeCount}} employee(s).',
 N'/main/payroll/process?periodId={{PayrollPeriodID}}'),

('PAYROLL_CALCULATION_FAILED', N'Payroll Calculation Failed', N'Payroll', 'HIGH', 1,
 N'Payroll Calculation Issue',
 N'Payroll calculation for {{PeriodName}} encountered an issue: {{ErrorSummary}}',
 N'/main/payroll/process?periodId={{PayrollPeriodID}}'),

('PAYROLL_RECORD_FINALIZED', N'Payroll Record Finalized', N'Payroll', 'NORMAL', 0,
 N'Payroll Record Finalized',
 N'Payroll record #{{PayrollRecordID}} for {{EmployeeName}} ({{EmployeeNumber}}) in {{PeriodName}} has been finalized.',
 N'/main/payroll/process?periodId={{PayrollPeriodID}}&recordId={{PayrollRecordID}}'),

('PAYROLL_APPROVAL_REQUIRED', N'Payroll Approval Required', N'Payroll', 'HIGH', 1,
 N'Payroll Approval Required',
 N'Payroll calculation for {{PeriodName}} is finalized and awaiting management sign-off.',
 N'/main/payroll/process?periodId={{PayrollPeriodID}}'),

('PAYROLL_FINALIZED', N'Payroll Finalized', N'Payroll', 'NORMAL', 1,
 N'Payroll Finalized',
 N'Payroll for {{PeriodName}} has been officially finalized and locked.',
 N'/main/payroll/process?periodId={{PayrollPeriodID}}'),

('PAYSLIP_PUBLISHED', N'Payslip Available', N'Payroll', 'HIGH', 1,
 N'Payslip Published',
 N'Your payslip for period {{PeriodName}} is now available for review and download.',
 N'/main/payroll/payslips'),

('PAYROLL_REVERSED', N'Payroll Reversed', N'Payroll', 'CRITICAL', 1,
 N'Payroll Calculation Reversed',
 N'Payroll calculation for period {{PeriodName}} has been reversed by authorized payroll personnel.',
 N'/main/payroll/process'),

-- Reports Module
('REPORT_EXPORT_COMPLETED', N'Report Export Ready', N'Reports', 'LOW', 0,
 N'Report Export Completed',
 N'Your {{ExportFormat}} export for ''{{ReportName}}'' is ready for download.',
 N'/main/reports'),

('REPORT_EXPORT_FAILED', N'Report Export Failed', N'Reports', 'NORMAL', 0,
 N'Report Export Failed',
 N'Exporting ''{{ReportName}}'' failed: {{FailureReason}}',
 N'/main/reports'),

-- Security Module
('PASSWORD_CHANGED', N'Password Changed', N'Security', 'HIGH', 1,
 N'Password Changed',
 N'Your account password was successfully updated on {{EventTime}}.',
 N'/main/dashboard'),

('ACCOUNT_LOCKED', N'Account Locked Out', N'Security', 'CRITICAL', 1,
 N'Security Alert: Account Locked',
 N'Your account was locked due to multiple consecutive failed authentication attempts.',
 N'/main/dashboard'),

('ACCOUNT_UNLOCKED', N'Account Unlocked', N'Security', 'HIGH', 1,
 N'Account Unlocked',
 N'Your user account was unlocked on {{EventTime}}.',
 N'/main/dashboard'),

('ROLE_CHANGED', N'Permissions Updated', N'Security', 'HIGH', 1,
 N'Permissions Updated',
 N'Your assigned roles or system access permissions were updated on {{EventTime}}.',
 N'/main/dashboard'),

('SECURITY_ALERT', N'Suspicious Security Activity', N'Security', 'CRITICAL', 1,
 N'Security Alert',
 N'Suspicious authorization failure or elevated access attempt detected on your account.',
 N'/main/audit');

-- Merge into GP_NotificationTypes
MERGE [dbo].[GP_NotificationTypes] AS target
USING @Types AS source
ON target.[NotificationCode] = source.[Code]
WHEN MATCHED THEN
    UPDATE SET
        target.[NotificationName] = source.[Name],
        target.[Module]           = source.[Module],
        target.[DefaultPriority]  = source.[Priority],
        target.[IsMandatory]      = source.[IsMandatory],
        target.[IsActive]         = 1,
        target.[UpdatedDate]      = SYSUTCDATETIME(),
        target.[UpdatedBy]        = 'SeedScript'
WHEN NOT MATCHED THEN
    INSERT ([NotificationCode], [NotificationName], [Module], [DefaultPriority], [IsMandatory], [IsActive], [CreatedDate], [CreatedBy])
    VALUES (source.[Code], source.[Name], source.[Module], source.[Priority], source.[IsMandatory], 1, SYSUTCDATETIME(), 'SeedScript');

PRINT '  + Synced ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + ' notification types in [dbo].[GP_NotificationTypes]';

-- Seed Templates for IN_APP and EMAIL channels
DECLARE @CursorCode NVARCHAR(50);
DECLARE @CursorTypeId INT;
DECLARE @CursorTitle NVARCHAR(300);
DECLARE @CursorMsg NVARCHAR(MAX);
DECLARE @CursorUrl NVARCHAR(500);

DECLARE curTypes CURSOR LOCAL FAST_FORWARD FOR
    SELECT t.[NotificationCode], t.[NotificationTypeID], s.[Title], s.[Message], s.[ActionURL]
    FROM [dbo].[GP_NotificationTypes] t
    JOIN @Types s ON t.[NotificationCode] = s.[Code];

OPEN curTypes;
FETCH NEXT FROM curTypes INTO @CursorCode, @CursorTypeId, @CursorTitle, @CursorMsg, @CursorUrl;

WHILE @@FETCH_STATUS = 0
BEGIN
    -- 1. IN_APP Template
    IF NOT EXISTS (
        SELECT 1 FROM [dbo].[GP_NotificationTemplates]
        WHERE [NotificationTypeID] = @CursorTypeId AND [Channel] = 'IN_APP'
    )
    BEGIN
        INSERT INTO [dbo].[GP_NotificationTemplates] (
            [NotificationTypeID], [Channel], [TitleTemplate], [MessageTemplate], [ActionURLTemplate], [IsActive], [CreatedDate], [CreatedBy]
        ) VALUES (
            @CursorTypeId, 'IN_APP', @CursorTitle, @CursorMsg, @CursorUrl, 1, SYSUTCDATETIME(), 'SeedScript'
        );
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_NotificationTemplates]
        SET [TitleTemplate]     = @CursorTitle,
            [MessageTemplate]   = @CursorMsg,
            [ActionURLTemplate] = @CursorUrl,
            [IsActive]          = 1,
            [UpdatedDate]       = SYSUTCDATETIME(),
            [UpdatedBy]         = 'SeedScript'
        WHERE [NotificationTypeID] = @CursorTypeId AND [Channel] = 'IN_APP';
    END

    -- 2. EMAIL Template
    IF NOT EXISTS (
        SELECT 1 FROM [dbo].[GP_NotificationTemplates]
        WHERE [NotificationTypeID] = @CursorTypeId AND [Channel] = 'EMAIL'
    )
    BEGIN
        INSERT INTO [dbo].[GP_NotificationTemplates] (
            [NotificationTypeID], [Channel], [TitleTemplate], [MessageTemplate], [ActionURLTemplate], [IsActive], [CreatedDate], [CreatedBy]
        ) VALUES (
            @CursorTypeId, 'EMAIL',
            CONCAT('[SE HR System] ', @CursorTitle),
            CONCAT('Hello,<br/><br/>', @CursorMsg, '<br/><br/>You may view the details here: <a href="{{AppBaseURL}}', @CursorUrl, '">View in System</a><br/><br/>Best regards,<br/>HR & Payroll Team'),
            @CursorUrl, 1, SYSUTCDATETIME(), 'SeedScript'
        );
    END
    ELSE
    BEGIN
        UPDATE [dbo].[GP_NotificationTemplates]
        SET [TitleTemplate]     = CONCAT('[SE HR System] ', @CursorTitle),
            [MessageTemplate]   = CONCAT('Hello,<br/><br/>', @CursorMsg, '<br/><br/>You may view the details here: <a href="{{AppBaseURL}}', @CursorUrl, '">View in System</a><br/><br/>Best regards,<br/>HR & Payroll Team'),
            [ActionURLTemplate] = @CursorUrl,
            [IsActive]          = 1,
            [UpdatedDate]       = SYSUTCDATETIME(),
            [UpdatedBy]         = 'SeedScript'
        WHERE [NotificationTypeID] = @CursorTypeId AND [Channel] = 'EMAIL';
    END

    FETCH NEXT FROM curTypes INTO @CursorCode, @CursorTypeId, @CursorTitle, @CursorMsg, @CursorUrl;
END;

CLOSE curTypes;
DEALLOCATE curTypes;

PRINT '  + Synced all notification templates in [dbo].[GP_NotificationTemplates]';
PRINT '====================================================================';
PRINT 'Notification Seed Data Completed Successfully';
PRINT '====================================================================';
