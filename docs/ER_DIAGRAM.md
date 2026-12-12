# HR, Attendance, Leave, Holiday & Payroll — Verified ER Diagram

> **Legend & Integrity Note:**  
> - **Solid lines (`||--o{`)** represent **enforced SQL Server `FOREIGN KEY` constraints** verified in `backend/SQL/*_Table_Setup.sql`.  
> - **Dashed lines (`||..o{` / `}o..o{`)** represent **processing or calculation links** executed by stored procedures (e.g., `dbo.ProcessDailyAttendance`, `dbo.CalculateLeaveRequestDays`, `dbo.ProcessEmployeePayroll`, `dbo.GetPayrollPreview`) where **no direct `FOREIGN KEY` constraint exists** in the database schema.

```mermaid
erDiagram
    GP_Departments ||--o{ GP_Designations : "has (FK_GP_Designations_Department)"
    GP_Departments ||--o{ GP_Employees : "employs (FK_GP_Employees_Department)"
    GP_Designations ||--o{ GP_Employees : "holds role (FK_GP_Employees_Designation)"
    GP_Employees ||--o{ GP_Employees : "reports to (FK_GP_Employees_ReportingManager)"

    GP_Employees ||--o{ GP_EmployeeShiftAssignments : "assigned (FK_GP_ShiftAssign_Emp)"
    GP_WorkShifts ||--o{ GP_EmployeeShiftAssignments : "scheduled in (FK_GP_ShiftAssign_Shift)"

    GP_Employees ||--o{ GP_EmployeeLeaveBalances : "owns (FK_GP_LeaveBalance_Emp)"
    GP_LeaveTypes ||--o{ GP_EmployeeLeaveBalances : "typed by (FK_GP_LeaveBalance_Type)"
    GP_Employees ||--o{ GP_LeaveRequests : "submits (FK_GP_LeaveReq_Emp)"
    GP_LeaveTypes ||--o{ GP_LeaveRequests : "categorizes (FK_GP_LeaveReq_Type)"
    GP_LeaveRequests ||--o{ GP_LeaveRequestApprovals : "routed via (FK_GP_LeaveApp_Req)"
    GP_Employees ||--o{ GP_LeaveRequestApprovals : "approves (FK_GP_LeaveApp_Approver)"
    GP_LeaveRequests ||--o{ GP_LeaveCancellationRequests : "cancelled by (FK_GP_LeaveCancel_Req)"
    GP_Employees ||--o{ GP_LeaveCancellationRequests : "requests cancel (FK_GP_LeaveCancel_Emp)"

    GP_AttendanceRecords ||--o{ GP_AttendanceCorrections : "corrected by (FK_GP_AttCorr_Record)"
    GP_Employees ||--o{ GP_AttendanceCorrections : "submits (FK_GP_AttCorr_Emp)"
    GP_AttendanceCorrections ||--o{ GP_AttendanceCorrectionApprovals : "approved via (FK_GP_AttCorrApp_Corr)"
    GP_Employees ||--o{ GP_AttendanceCorrectionApprovals : "approves (FK_GP_AttCorrApp_Emp)"

    GP_Employees ||--o{ GP_EmployeeSalaryHistory : "has revisions (FK_GP_EmpSalaryHistory_Emp)"
    GP_EmployeeSalaryHistory ||--o{ GP_EmployeeSalaryComponents : "includes (FK_GP_EmpSalaryComp_Hist)"
    GP_SalaryComponents ||--o{ GP_EmployeeSalaryComponents : "configures (FK_GP_EmpSalaryComp_Comp)"

    GP_SalaryComponents ||--o{ GP_PayrollSettings : "OT / Unpaid Leave comp (FK_GP_PayrollSettings_*)"
    GP_PayrollPeriods ||--o{ GP_PayrollRecords : "contains (FK_GP_PayrollRecords_Period)"
    GP_Employees ||--o{ GP_PayrollRecords : "paid in (FK_GP_PayrollRecords_Employee)"
    GP_PayrollSettings ||--o{ GP_PayrollRecords : "governed by (FK_GP_PayrollRecords_Setting)"
    GP_PayrollRecords ||--o{ GP_PayrollItems : "breaks down into (FK_GP_PayrollItems_Record)"
    GP_PayrollPeriods ||--o{ GP_PayrollValidationResults : "validates (FK_GP_PayrollVal_Period)"
    GP_Employees ||--o{ GP_PayrollValidationResults : "validated for (FK_GP_PayrollVal_Employee)"

    %% Processing & Calculation Links (Dashed Lines — No Direct Foreign Key)
    GP_BiometricLogs }o..o{ GP_AttendanceRecords : "processed into"
    GP_Holidays }o..o{ GP_AttendanceRecords : "influences attendance status"
    GP_AttendanceRecords }o..o{ GP_PayrollRecords : "used in payroll calculation"

    GP_Employees ||..o{ GP_BiometricLogs : "matched by BiometricEmployeeCode"
    GP_Employees ||..o{ GP_AttendanceRecords : "recorded for (EmployeeID, no FK)"
    GP_WorkShifts ||..o{ GP_AttendanceRecords : "resolved shift (ShiftID, no FK)"
    GP_LeaveRequests |o..o{ GP_AttendanceRecords : "reconciles ON_LEAVE (LeaveRequestID, no FK)"
    GP_Holidays }o..o{ GP_LeaveRequests : "excludes from working days"
    GP_Holidays }o..o{ GP_PayrollRecords : "reduces scheduled working days"
    GP_LeaveRequests }o..o{ GP_PayrollRecords : "feeds paid/unpaid leave days"

    GP_Employees {
        int EmployeeID PK
        nvarchar EmployeeNumber UK
        nvarchar BiometricEmployeeCode
        int DepartmentID FK
        int DesignationID FK
        int ReportingManagerID FK
        date HireDate
        date TerminationDate
        bit IsActive
    }

    GP_BiometricLogs {
        bigint BiometricLogID PK
        nvarchar SourceRecordID
        nvarchar BiometricEmployeeCode
        datetime2 PunchTime
        nvarchar PunchType
        nvarchar DeviceID
        bit IsProcessed
    }

    GP_AttendanceRecords {
        bigint AttendanceRecordID PK
        int EmployeeID
        date AttendanceDate
        int ShiftID
        datetime2 FirstCheckIn
        datetime2 LastCheckOut
        int WorkedMinutes
        int LateMinutes
        int EarlyDepartureMinutes
        int OvertimeMinutes
        nvarchar AttendanceStatus
        bigint LeaveRequestID
        bit IsFinalized
    }

    GP_Holidays {
        int HolidayID PK
        nvarchar HolidayCode UK
        nvarchar HolidayName
        date HolidayDate
        nvarchar HolidayType
        bit IsHalfDay
        bit IsRecurring
        bit IsActive
    }

    GP_LeaveRequests {
        bigint LeaveRequestID PK
        nvarchar RequestNumber UK
        int EmployeeID FK
        int LeaveTypeID FK
        date StartDate
        date EndDate
        decimal RequestedDays
        bit IsHalfDay
        nvarchar RequestStatus
    }

    GP_PayrollPeriods {
        int PayrollPeriodID PK
        nvarchar PeriodCode UK
        date StartDate
        date EndDate
        nvarchar Status
    }

    GP_PayrollSettings {
        int SettingID PK
        decimal StandardDailyHours
        decimal OvertimeMultiplier
        nvarchar OvertimeCalculationPolicy
        nvarchar UnpaidLeaveCalculationPolicy
        nvarchar MissingAttendancePolicy
        bit RequireApprovedAttendance
        bit RequireApprovedOvertime
        int OvertimeSalaryComponentID FK
        int UnpaidLeaveSalaryComponentID FK
        bit IsActive
    }

    GP_PayrollRecords {
        bigint PayrollRecordID PK
        int PayrollPeriodID FK
        int EmployeeID FK
        int SettingID FK
        decimal BasicSalary
        decimal ScheduledWorkingDays
        decimal WorkedDays
        decimal PaidLeaveDays
        decimal UnpaidLeaveDays
        decimal AbsentDays
        int OvertimeMinutes
        decimal OvertimeAmount
        decimal GrossSalary
        decimal NetSalary
        bit IsFinalized
    }
```

## Process Trace Summary

1. **Biometric Logs → Daily Attendance (`dbo.ImportBiometricPunchLogs` → `dbo.ProcessDailyAttendance`):**
   - `GP_BiometricLogs` stores raw terminal punches keyed by `BiometricEmployeeCode` + `PunchTime`.
   - `dbo.ProcessDailyAttendance` matches `GP_Employees.BiometricEmployeeCode`, evaluates the employee's active `GP_WorkShifts` punch window (`SchedStart - 2h` to `SchedEnd + 4h`), computes `WorkedMinutes`, `LateMinutes`, `EarlyDepartureMinutes`, `OvertimeMinutes`, and `AttendanceStatus`, sets `GP_BiometricLogs.IsProcessed = 1`, and upserts `GP_AttendanceRecords`.
2. **Holidays → Attendance Status & Working Days (`GP_Holidays`):**
   - `dbo.ProcessDailyAttendance` checks `GP_Holidays` (both exact `HolidayDate` and `IsRecurring = 1` month/day matches) and assigns `AttendanceStatus = 'HOLIDAY'` when no punches exist.
   - `dbo.ValidateEmployeePayroll`, `dbo.ProcessEmployeePayroll`, and `dbo.GetPayrollPreview` deduct active exact and recurring holidays from `ScheduledWorkingDays` and exclude them from leave day counts.
3. **Approved Leave → Attendance & Payroll (`GP_LeaveRequests`):**
   - `dbo.ProcessDailyAttendance` checks `GP_LeaveRequests` (`RequestStatus = 'APPROVED'`, `IsActive = 1`, `@AttendanceDate BETWEEN StartDate AND EndDate`) and records `AttendanceStatus = 'ON_LEAVE'` with `LeaveRequestID`.
   - `dbo.ProcessEmployeePayroll` computes shift- and holiday-aware `PaidLeaveDays` and `UnpaidLeaveDays` from approved `GP_LeaveRequests`.
4. **Finalized Attendance, Worked Time & Overtime → Payroll (`GP_AttendanceRecords` → `GP_PayrollRecords`):**
   - `dbo.FinalizeAttendanceRecords` locks attendance rows (`IsFinalized = 1`).
   - `dbo.ValidateEmployeePayroll`, `dbo.ProcessEmployeePayroll`, and `dbo.GetPayrollPreview` aggregate `WorkedDays`, `AbsentDays`, and `OvertimeMinutes` from `GP_AttendanceRecords` (enforcing `IsFinalized = 1` when `RequireApprovedAttendance = 1` / `RequireApprovedOvertime = 1`) and generate the overtime earning line item in `GP_PayrollItems`.
