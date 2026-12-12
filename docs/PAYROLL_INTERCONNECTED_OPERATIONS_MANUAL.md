# Enterprise HR, Attendance, Leave & Payroll System
## Comprehensive Operations & Architectural Interconnection Manual

> **Document Version**: 2.4.0  
> **System Architecture**: ASP.NET Core Web API (Backend) + Next.js 16 (App Router / TypeScript / Tailwind CSS) + Microsoft SQL Server 2025 Express  
> **Author**: Google DeepMind / Antigravity Engineering  
> **Last Updated**: November 8, 2026

---

## Executive Summary

The **SE-Group-Project Enterprise Management Suite** is a unified human capital and financial accounting platform. Rather than operating as isolated silos, every subsystem—from physical biometric badge swipes to digital salary disbursements—is connected through deterministic calculation policies, strict validation gates, and immutable audit logs.

This manual explains how every module in the platform operates, how data flows between components, how business rules and mathematical formulas are applied, and how administrators, HR managers, and payroll officers collaborate across the lifecycle.

```mermaid
flowchart TD
    subgraph M1["Module 1: HR Master & Foundation"]
        COMP_PROF["Company Profile & Tax IDs"]
        DEP_DESIG["Departments, Designations & Levels"]
        EMP_DIR["Employee Master Directory"]
        SHIFTS["Work Shifts & Shift Assignments"]
        HOLIDAYS["Company Holidays & CBSL Calendar"]
    end

    subgraph M2["Module 2: Time & Absence Engine"]
        BIOMETRIC["Biometric Logs & Punch Events"]
        ATTENDANCE["Daily Attendance Reconciliation"]
        CORRECTIONS["Punch Corrections & Approvals"]
        LEAVE_QUOTA["Leave Balances & Entitlements"]
        LEAVE_REQS["Leave Requests, Approvals & Cancellations"]
    end

    subgraph M3["Module 3: Payroll Settings Engine"]
        CONFIG["Active Payroll Settings Policy"]
        STD_HOURS["Standard Daily Hours Baseline"]
        MISSING_POL["Missing Attendance Policy: Absent / Half / Ignore / Block"]
        OT_ENGINE["Overtime Engine: Hourly Rate & Multiplier"]
        UL_ENGINE["Unpaid Leave Engine: Daily Proration Formulas"]
        GOV_GATES["Governance Flags: Approved Att & OT Enforced"]
    end

    subgraph M4["Module 4: Compensation & Salary Master"]
        SAL_COMP["Salary Components: Earnings & Deductions"]
        EMP_SAL["Employee Base Salaries & Allowances"]
    end

    subgraph M5["Module 5: Payroll Period & Calculation Engine"]
        PERIOD["Payroll Period: Draft -> Open -> Processing -> Reviewed -> Finalized"]
        PREFLIGHT["Readiness Diagnostics & Pre-flight Validator"]
        BATCH_CALC["Period Calculation Engine: usp_ProcessPayroll"]
        PAY_ITEMS["Itemized Earnings, Deductions & Net Reconciliation"]
    end

    subgraph M6["Module 6: Financial Outputs & Compliance"]
        PAYSLIP["QuestPDF Digital Payslips with Net in Words"]
        REGISTER["ClosedXML Excel Payroll Register with SUM Formulas"]
        TAX_REP["Statutory EPF/ETF & APIT Compliance Reports"]
        AUDIT["Immutable Audit Trail: dbo.usp_InsertAuditTrail"]
    end

    %% Interconnections
    COMP_PROF --> PAYSLIP
    DEP_DESIG --> EMP_DIR
    EMP_DIR --> SHIFTS
    EMP_DIR --> EMP_SAL
    EMP_DIR --> LEAVE_QUOTA

    SHIFTS --> ATTENDANCE
    HOLIDAYS --> ATTENDANCE
    BIOMETRIC --> ATTENDANCE
    CORRECTIONS --> ATTENDANCE
    LEAVE_REQS --> ATTENDANCE

    SAL_COMP --> EMP_SAL
    CONFIG -->|Links Earning Component| SAL_COMP
    CONFIG -->|Links Deduction Component| SAL_COMP

    CONFIG --> PREFLIGHT
    PERIOD --> PREFLIGHT
    ATTENDANCE --> PREFLIGHT
    EMP_SAL --> PREFLIGHT

    PREFLIGHT --> BATCH_CALC
    ATTENDANCE --> BATCH_CALC
    EMP_SAL --> BATCH_CALC
    CONFIG --> BATCH_CALC
    PERIOD --> BATCH_CALC

    BATCH_CALC --> PAY_ITEMS
    PAY_ITEMS --> PAYSLIP
    PAY_ITEMS --> REGISTER
    PAY_ITEMS --> TAX_REP
    BATCH_CALC --> AUDIT
    PERIOD --> AUDIT
```

---

## 1. Subsystem Interconnection Matrix

The following matrix documents the exact contract, dependency direction, and synchronization trigger connecting each component:

| Source Module | Target Module | Interconnection Mechanism | Business Rule Enforced |
| :--- | :--- | :--- | :--- |
| **Work Shifts & Holidays** | **Daily Attendance** | `GP_AttendanceRecords` generator | Standard working hours, grace periods, rest days, and public holiday overtime eligibility. |
| **Biometric Devices** | **Daily Attendance** | `GP_BiometricLogs` punch matcher | In/Out punch pairing, auto-computation of early departure, tardiness, and raw overtime minutes. |
| **Attendance Corrections** | **Daily Attendance** | `GP_AttendanceCorrections` approval | Unrecorded or adjusted biometric logs require manager approval before updating worked hours. |
| **Leave Management** | **Daily Attendance** | `GP_LeaveRequests` status check | Approved full-day and half-day leaves override absenteeism marks with categorized leave status. |
| **Daily Attendance** | **Payroll Calculation** | `usp_ProcessPayroll` batch cursor | Worked days, unpaid absence days, and approved overtime minutes feed directly into payroll math. |
| **Salary Components** | **Employee Salary** | `GP_EmployeeSalaryComponents` | Determines whether an allowance/deduction is fixed, percentage-based, taxable, or subject to EPF/ETF. |
| **Payroll Settings** | **Salary Components** | `OvertimeSalaryComponentID` & `UnpaidLeaveSalaryComponentID` | Automatically credits calculated overtime and debits unpaid leave deductions into authorized ledger lines. |
| **Payroll Settings** | **Payroll Calculation** | `GP_PayrollSettings` (Active Policy) | Enforces statutory overtime multipliers, unrecorded attendance treatment, and proration formulas. |
| **Payroll Periods** | **Leave Cancellations** | `GP_LeaveCancellationRequests` validator | **Payroll Lockout**: Employees cannot cancel an approved leave if the associated payroll period is processed or finalized. |
| **Payroll Calculation** | **Payslip Generation** | `dbo.GetEmployeePayslipData` | In-memory QuestPDF generation requires reconciled, finalized payroll records; unfinalized periods throw error `59102`. |
| **All Modules** | **Audit Trail** | `dbo.usp_InsertAuditTrail` | All inserts, updates, status changes, and parameter adjustments record actor, IP, timestamp, and delta. |

---

## 2. Master Foundations & Organizational Structure

### 2.1 Company Profile (`dbo.GP_CompanyProfile`)
The Company Profile serves as the legal entity identity across all downstream documents:
- **Corporate Metadata**: Legal Company Name, Business Registration Number (BRN), Employer Tax Identification Number (TIN), and Employer EPF/ETF Registration Number.
- **Reporting Branding**: High-resolution corporate logo rendered into QuestPDF headers and ClosedXML workbooks.
- **Base Financial Currency**: System-wide accounting currency (default: `LKR`), controlling symbol formatting and the integer-to-text currency verbalization engine.
- **Authorized Signatory**: Configurable signatory name, designation, and signature stamp displayed on executive payroll registers and official compensation letters.

### 2.2 Department, Designation & Job Level Matrix
- **Departments (`dbo.GP_Departments`)**: Logical operational units (e.g., Engineering, Finance, Operations) used for department-level budget allocation, batch filtering, and permission scoping.
- **Designations (`dbo.GP_Designations`)**: Position titles defining job responsibilities and default compensation bands.
- **Job Levels (`dbo.GP_JobLevels`)**: Numeric grading scale (e.g., Grade 1 to Grade 10) governing overtime eligibility, leave quotas, and statutory allowance ceilings.

### 2.3 Work Shifts & Shift Assignments
1. **Work Shift Definition (`dbo.GP_WorkShifts`)**:
   - `StartTime` and `EndTime` (e.g., `08:30` to `17:00`).
   - `StandardDailyHours` (e.g., `8.00` hours).
   - `GracePeriodMinutes` (e.g., `15` minutes before late status triggers).
   - `HalfDayThresholdHours` (e.g., minimum `4.00` hours to qualify for half-day attendance).
2. **Shift Assignments (`dbo.GP_EmployeeShiftAssignments`)**:
   - Maps each active employee to an operational shift for specific date ranges.
   - Supports permanent shift assignments, weekly rotating rosters, and temporary shift swaps.

---

## 3. Time, Attendance & Absence Reconciliation Engine

```mermaid
sequenceDiagram
    autonumber
    actor Employee
    participant Device as Biometric Terminal
    participant Att as Attendance Engine
    participant Mgr as Reporting Manager
    participant Leave as Leave Engine
    participant Pay as Payroll Settings Gate

    Device->>Att: Ingest raw punch timestamp (GP_BiometricLogs)
    Att->>Att: Match In/Out punches against GP_WorkShifts
    alt Missing punch or late arrival
        Employee->>Mgr: Submit Attendance Correction Request
        Mgr->>Att: Approve Correction (GP_AttendanceCorrections)
    end
    alt Scheduled Absence
        Employee->>Leave: Apply for Leave (GP_LeaveRequests)
        Mgr->>Leave: Approve Leave Request
        Leave->>Att: Mark Day as Approved Leave (Full or Half Day)
    end
    Att->>Pay: Attendance Record Finalized
    Pay->>Pay: Check RequireApprovedAttendance & MissingAttendancePolicy
```

### 3.1 Biometric Ingestion & Punch Matching
Physical fingerprint and facial recognition scanners transmit raw check-in/check-out logs to `dbo.GP_BiometricLogs`. The automated attendance parser matches logs to the assigned work shift:
- **Tardiness Calculation**: If `FirstPunchIn > ShiftStartTime + GracePeriodMinutes`, late minutes are recorded.
- **Early Departure Calculation**: If `LastPunchOut < ShiftEndTime`, early departure minutes are recorded.
- **Raw Overtime Computation**: Work performed past scheduled shift hours accumulates as raw overtime minutes.

### 3.2 Attendance Corrections (`dbo.GP_AttendanceCorrections`)
If an employee forgets to clock in/out, or conducts off-site client duty:
1. The employee submits an attendance correction request specifying punch adjustment times and business justification.
2. The designated reporting manager reviews the request.
3. Upon approval (`dbo.GP_AttendanceCorrectionApprovals`), the underlying `GP_AttendanceRecords` row is atomically updated, logging actor ID and approval notes.

### 3.3 Leave Management & Payroll Interlock
- **Paid Leaves (Annual, Casual, Medical)**: Absences backed by an approved paid leave maintain 100% of standard scheduled pay.
- **Unpaid Leaves (LWP)**: Approved leaves under the `UNPAID` leave category are flagged for salary proration.
- **Payroll Lockout Protection**:
  > [!IMPORTANT]
  > Under `dbo.SubmitLeaveCancellationRequest`, an employee or manager is strictly blocked from cancelling an approved leave if the target date falls within a payroll period that is already in `PROCESSING`, `REVIEWED`, or `FINALIZED` status. This prevents retroactive salary miscalculations.

---

## 4. Payroll Settings Configuration Architecture

The Payroll Settings Configuration Engine (`/main/payroll/settings`) is the central control center that dictates how every attendance log, overtime minute, and absence day is converted into currency amounts.

```mermaid
classDiagram
    class PayrollSettings {
        +int SettingID
        +string SettingCode
        +string SettingName
        +decimal StandardDailyHours
        +string OvertimeCalculationPolicy
        +decimal OvertimeMultiplier
        +int? OvertimeSalaryComponentID
        +string UnpaidLeaveCalculationPolicy
        +int? UnpaidLeaveSalaryComponentID
        +string MissingAttendancePolicy
        +bool RequireApprovedAttendance
        +bool RequireApprovedOvertime
        +datetime EffectiveFrom
        +datetime? EffectiveTo
        +bool IsActive
    }
    class SalaryComponent {
        +int SalaryComponentID
        +string ComponentCode
        +string ComponentName
        +string ComponentType
        +string CalculationType
    }
    class AttendanceRecord {
        +int AttendanceID
        +int EmployeeID
        +decimal WorkedHours
        +decimal OvertimeMinutes
        +bool IsOvertimeApproved
        +string AttendanceStatus
    }
    class PayrollProcess {
        +int PeriodID
        +decimal GrossEarnings
        +decimal TotalDeductions
        +decimal NetPay
    }

    PayrollSettings o-- SalaryComponent : References Earning & Deduction Components
    AttendanceRecord --> PayrollProcess : Feeds Hours & Days
    PayrollSettings --> PayrollProcess : Governs Calculation Rules
```

### 4.1 Section A — Configuration Identity
- **Setting Code**: An immutable uppercase identifier (e.g. `PAY_CORP_2026_01`) unique across the organization.
- **Setting Name**: Descriptive policy title (e.g. `Standard Corporate 8h OT1.5 Policy`).
- **Description**: Optional multi-line field (up to 500 characters) documenting the policy rationale, labor union agreements, or applicability scope.

### 4.2 Section B — Standard Working Time & Missing Attendance
- **Standard Daily Hours**: The statutory expected working duration per day (default: `8.00` hours).
  - Used as the denominator to compute scheduled working hours:
    $$\text{Period Scheduled Hours} = \text{Scheduled Working Days} \times \text{StandardDailyHours}$$
- **Missing Attendance Policy**: Defines automated action when an employee has no biometric check-in and no approved leave on a scheduled workday:
  1. `ABSENT`: Employee is marked as an unexcused absence; unpaid leave daily deduction is applied automatically.
  2. `HALF_DAY`: Deducts half of `StandardDailyHours` from worked time.
  3. `IGNORE`: Assumes full scheduled hours worked without deductions (trust-based model).
  4. `BLOCK`: Hard stop; raises a blocking validation error preventing the payroll period from calculating until the exception is resolved.

### 4.3 Section C — Overtime Calculation Engine
Controls how surplus worked minutes convert to earnings:

$$\text{Hourly Base Rate} = \begin{cases} 
\frac{\text{Basic Salary}}{\text{Period Scheduled Hours}}, & \text{if Policy} = \text{BASIC\_HOURLY} \\[8pt]
\frac{\text{Gross Salary}}{\text{Period Scheduled Hours}}, & \text{if Policy} = \text{GROSS\_HOURLY}
\end{cases}$$

$$\text{Overtime Pay} = \text{Hourly Base Rate} \times \text{OvertimeMultiplier} \times \left( \frac{\text{Eligible Overtime Minutes}}{60} \right)$$

- **Overtime Multiplier**: Statutory standard multiplier (typically `1.50` for 150%, or `2.00` for 200% on rest/holiday days).
- **Overtime Salary Component**: Must be an active component of type `EARNING`. Calculated overtime pay is credited under this component on the payslip.
- **Policy = `NONE`**: If disabled, multiplier and component bindings are disabled; raw overtime minutes produce zero earnings.

### 4.4 Section D — Unpaid Leave Deduction Engine
Controls how unworked or unapproved absence days reduce base earnings:

| Unpaid Leave Policy | Proration Formula for Daily Rate |
| :--- | :--- |
| `BASIC_SCHEDULED_DAYS` | $\text{Daily Rate} = \frac{\text{Basic Salary}}{\text{Scheduled Working Days in Period}}$ |
| `GROSS_SCHEDULED_DAYS` | $\text{Daily Rate} = \frac{\text{Gross Salary}}{\text{Scheduled Working Days in Period}}$ |
| `BASIC_CALENDAR_DAYS` | $\text{Daily Rate} = \frac{\text{Basic Salary}}{\text{Total Calendar Days in Month (e.g. 28, 30, 31)}}$ |
| `GROSS_CALENDAR_DAYS` | $\text{Daily Rate} = \frac{\text{Gross Salary}}{\text{Total Calendar Days in Month}}$ |
| `NONE` | $\text{Daily Rate} = 0$ (Absences are tracked for analytics but do not reduce base pay) |

$$\text{Total Unpaid Deduction} = \text{Daily Rate} \times \text{Unpaid Absence Days}$$

- **Unpaid Leave Salary Component**: Must be an active component of type `DEDUCTION`. The computed reduction is booked under this ledger item on the payslip.

### 4.5 Section E — Approval & Governance Requirements
1. **Require Approved Attendance (`RequireApprovedAttendance`)**:
   - When **Enabled**: Attendance records in `DRAFT` or unverified status block payroll batch calculation. All attendance must be finalized.
   - When **Disabled**: Draft records are ingested directly.
2. **Require Approved Overtime (`RequireApprovedOvertime`)**:
   - When **Enabled**: Only overtime minutes explicitly reviewed and approved by managers via `GP_AttendanceRecords.IsOvertimeApproved = 1` are factored into the overtime formula.
   - When **Disabled**: All biometric overtime minutes beyond shift thresholds are paid automatically.

### 4.6 Section F — Effective Period & Atomic Activation
- **Effective Dates**: `EffectiveFrom` is required; `EffectiveTo` is optional (empty signifies an open-ended policy).
- **Single Active Policy Invariant**: Exactly **one** configuration can hold `IsActive = 1` at any given moment. When activating an inactive configuration via `ConfirmDialog`:
  $$\text{Old Active Setting} \xrightarrow{\text{Atomically Deactivated}} \text{New Setting Activated}$$
  This ensures zero ambiguity regarding which calculation rules govern upcoming period runs.

---

## 5. Compensation & Salary Components Master

### 5.1 Salary Component Registry (`dbo.GP_SalaryComponents`)
Every monetary line item on a payslip belongs to an authorized Salary Component:
- **Component Type**:
  - `EARNING`: Increases gross pay (e.g., Basic Salary, Fixed Allowance, Cost of Living Allowance, Overtime Pay).
  - `DEDUCTION`: Decreases net pay (e.g., Unpaid Leave Deduction, Loan Repayment, Salary Advance, APIT).
  - `STATUTORY`: Employer and employee mandatory compliance funds (EPF Employee 8%, EPF Employer 12%, ETF Employer 3%).
- **Calculation Type**:
  - `FIXED`: Absolute static currency amount.
  - `PERCENTAGE`: Calculated as a percentage of another component (e.g., EPF Employee = 8% of Basic Salary).
  - `FORMULA`: Dynamically computed by backend stored procedures (e.g., Overtime and Unpaid Leave).

### 5.2 Employee Salary Structures (`dbo.GP_EmployeeSalaryHistory`)
- Tracks historical changes to an employee's compensation package with audit trails.
- Links an employee to their specific recurring earnings and deductions in `dbo.GP_EmployeeSalaryComponents`.
- Enforces effective dating: each salary revision has an `EffectiveStartDate` and `EffectiveEndDate`.

---

## 6. Period Lifecycle & Batch Calculation Engine

```mermaid
stateDiagram-v2
    [*] --> DRAFT : Create Period (Year, Month, Dates)
    DRAFT --> OPEN : Open Period (Locks Date Boundaries)
    OPEN --> PROCESSING : Start Batch Calculation
    PROCESSING --> PROCESSING : Recalculate / Rectify Issues
    PROCESSING --> REVIEWED : Mark Reviewed (Manager Sign-off)
    REVIEWED --> FINALIZED : Finalize Period (Permanent Lock)
    FINALIZED --> [*] : Immutable / Payslips Released

    note right of DRAFT: Dates can be modified.\nNo calculations permitted.
    note right of OPEN: Pre-flight readiness check active.\nDates permanently locked.
    note right of PROCESSING: usp_ProcessPayroll executes.\nAttendance & settings applied.
    note right of FINALIZED: No further edits or rollbacks.\nPDF payslips unlocked for employees.
```

### 6.1 Payroll Period Lifecycle (`dbo.GP_PayrollPeriods`)
1. **`DRAFT`**: Period is initialized with `PeriodCode` (e.g., `PAY_2026_11`), `PayrollYear`, `PayrollMonth`, `StartDate`, `EndDate`, and `PaymentDate`. Dates can be adjusted.
2. **`OPEN`**: Period boundaries are locked. Pre-flight diagnostics activate. Ready to accept attendance records.
3. **`PROCESSING`**: The calculation engine `dbo.usp_ProcessPayroll` executes across all eligible active employees. Line items and validation results are generated.
4. **`REVIEWED`**: Finance manager reviews the preliminary register and validates variance reports.
5. **`FINALIZED`**: Period is permanently locked. No data changes are permitted. Employee self-service PDF payslips become available.

### 6.2 Pre-flight Readiness Diagnostics (`GET /api/PayrollSettings/readiness`)
Before batch processing begins, the pre-flight engine validates system readiness across 6 diagnostic checkpoints:

```
[Diagnostic Check 1] Active Policy Validation
  └── PASS: Configuration [PAY_CORP_2026_01] is active and within effective dates.
[Diagnostic Check 2] Overtime Component Linkage
  └── PASS: Component [OT_STD - Standard Overtime Pay] exists and is active.
[Diagnostic Check 3] Unpaid Leave Component Linkage
  └── PASS: Component [UNP_DED - Unpaid Leave Deduction] exists and is active.
[Diagnostic Check 4] Company Profile Verification
  └── PASS: Active profile found with legal TIN, EPF registration, and LKR currency.
[Diagnostic Check 5] Attendance Status Verification
  └── PASS: All 450 scheduled attendance records are marked as FINALIZED.
[Diagnostic Check 6] Salary Assignment Verification
  └── PASS: All active employees have approved salary master records.
```

If any check fails with severity `ERROR`, the batch processing action is disabled, and an actionable issue checklist is displayed on the dashboard.

### 6.3 The Batch Processing Algorithm (`dbo.usp_ProcessPayroll`)
When triggered for an open period, the backend stored procedure executes the following pipeline inside an isolated transaction:

```mermaid
flowchart TD
    START([Start Batch Processing]) --> LOCK[Lock Period Row via UPDLOCK, ROWLOCK]
    LOCK --> ITER[Cursor over Active Employees]

    ITER --> FETCH_SAL[Fetch Base Salary & Recurring Components]
    FETCH_SAL --> FETCH_ATT[Fetch Period Attendance Summary: Worked Days, Absences, OT Minutes]

    FETCH_ATT --> CALC_OT[Compute Overtime Earnings via Active Policy Formula]
    CALC_OT --> CALC_UL[Compute Unpaid Leave Deduction via Active Policy Formula]

    CALC_UL --> CALC_STAT[Compute Statutory Funds: EPF 8%, EPF 12%, ETF 3%]
    CALC_STAT --> AGG[Aggregate Gross Earnings & Total Deductions]

    AGG --> RECON{Reconciliation Check:<br/>Net == Gross - Deductions?}
    RECON -- No --> ROLLBACK[Log Blocking Error & Rollback Transaction]
    RECON -- Yes --> WRITE_ITEMS[Persist GP_PayrollRecords & GP_PayrollItems]

    WRITE_ITEMS --> NEXT{More Employees?}
    NEXT -- Yes --> ITER
    NEXT -- No --> AUDIT_LOG[Log Batch Completion to GP_AuditTrail]
    AUDIT_LOG --> END([Complete - Return Status])
```

---

## 7. Financial Outputs, Documentation & Statutory Compliance

### 7.1 QuestPDF Digital Payslip Engine
Digital payslips are rendered in-memory using the C# **QuestPDF** engine without relying on external web browser rendering or vulnerable intermediate HTML tools.

- **Non-Gross Net Earnings Check**: The engine verifies mathematical reconciliation before rendering:
  $$\text{Net Pay} = \text{Gross Earnings} - \text{Total Deductions}$$
- **Currency Verbalization**: Automatically translates the net payment figure into legal written English:
  > *Example*: `LKR 184,750.00` $\rightarrow$ *"One Hundred Eighty-Four Thousand Seven Hundred Fifty Sri Lankan Rupees and Zero Cents Only"*.
- **Security & Authorization Boundaries**:
  - Administrators and HR Officers can view/download all payslips.
  - Standard employees are restricted to their own `EmployeeID`. Attempting to access another employee's payslip is rejected with **HTTP 403 Forbidden** and logged in the audit trail as `REJECTED_ACCESS`.
  - Unfinalized payslips are strictly blocked from distribution (Error `59102`).

### 7.2 ClosedXML Payroll Register (Excel Workbook)
For corporate accounting and banking uploads, the system exports a multi-tab Microsoft Excel workbook:
- **Corporate Styling**: Styled headers, alternating row striping, and auto-fitted columns.
- **Dynamic Formulas**: Total rows use real Excel formulas (`=SUM(E2:E45)`) rather than hardcoded totals, enabling finance officers to audit spreadsheets interactively.
- **Data Segregation**: Tabs for Department Summary, Employee Register, Overtime Breakdown, and Statutory Remittance.

### 7.3 Statutory EPF/ETF & APIT Compliance
- **Employee EPF (8%)**: Deducted from total earnings subject to EPF.
- **Employer EPF (12%)**: Company contribution; tracked for statutory reporting without deducting from employee net pay.
- **Employer ETF (3%)**: Company trust fund remittance.
- **Advance Personal Income Tax (APIT)**: Tiered progressive tax schedule computed and itemized under statutory deductions.

---

## 8. Step-by-Step Operator Runbooks

### Runbook A: Setting Up a New Payroll Policy Configuration
1. Navigate to **Payroll > Settings & Calculation Policies** (`/main/payroll/settings`).
2. Click **New Configuration** in the top action bar to open the redesigned 6-section form dialog.
3. In **Section A (Identity)**, enter a unique `Setting Code` (e.g., `PAY_EXEC_2026_01`), a descriptive `Setting Name`, and optional operational scope notes.
4. In **Section B (Working Time)**, verify `Standard Daily Hours` (default: `8.00`) and choose the `Missing Attendance Policy` (`ABSENT`, `HALF_DAY`, `IGNORE`, or `BLOCK`).
5. In **Section C (Overtime)**, select the calculation method (`BASIC_HOURLY` or `GROSS_HOURLY`), verify the multiplier (`1.50`), and pick an active `EARNING` component. (If overtime is unpaid, select `NONE`).
6. In **Section D (Unpaid Leave)**, choose the proration method (e.g., `BASIC_SCHEDULED_DAYS`) and select an active `DEDUCTION` component.
7. In **Section E (Governance)**, toggle `Require Approved Attendance` and `Require Approved Overtime` according to organizational policy.
8. In **Section F (Period)**, set the `Effective From` date.
9. Click **Create Configuration**. The system validates all inputs; if valid, the configuration is saved as `INACTIVE`.
10. To make it the active governing rule, locate it in the data table and click **Activate**. Confirm the action in the prompt.

### Runbook B: Monthly Payroll Execution Pipeline
```mermaid
flowchart LR
    A["1. Lock Month-End Attendance"] --> B["2. Open Payroll Period"]
    B --> C["3. Review Pre-flight Readiness"]
    C --> D["4. Execute Batch Calculation"]
    D --> E["5. Audit Variance Register"]
    E --> F["6. Finalize Period & Issue Payslips"]
```

1. **Step 1: Attendance Cutoff**:
   - HR validates that all biometric punch logs are ingested.
   - Pending punch corrections and leave requests are approved or rejected.
   - Attendance records for the period are finalized.
2. **Step 2: Period Opening**:
   - Navigate to **Payroll > Periods** (`/main/payroll/periods`).
   - Create the period for the month if not already present.
   - Change period status from `DRAFT` to `OPEN`.
3. **Step 3: Pre-flight Verification**:
   - Check the **Readiness Diagnostic Checklist** on `/main/payroll/settings`. Ensure zero blocking issues are flagged.
4. **Step 4: Batch Calculation**:
   - Navigate to **Payroll > Process** (`/main/payroll/process`).
   - Select the open period and click **Process Payroll**.
   - Monitor the real-time progress bar until 100% of employee calculations are reconciled.
5. **Step 5: Review & Reconciliation**:
   - Export the **Payroll Register** Excel report.
   - Review gross-to-net summaries, overtime hours, and unpaid deductions.
   - Promote period status from `PROCESSING` to `REVIEWED`.
6. **Step 6: Finalization & Disbursement**:
   - Advance period status to `FINALIZED`.
   - Export the bank transfer file.
   - Notify employees; digital PDF payslips become accessible in their personal dashboards.

---

## 9. Security, Access Controls & Audit Governance

### 9.1 Granular Access Control Identifiers (AccessID)
Access to system capabilities is strictly gated through database-enforced permissions (`dbo.GP_AccessList`):

| Access ID | Module Name | Route | Minimum Role Level | Description |
| :---: | :--- | :--- | :--- | :--- |
| `7001` | **Payroll Processing** | `/main/payroll/process` | Payroll Administrator | Execute batch calculation, view validation results, retry errors. |
| `7002` | **Salary Slips & Reports** | `/main/payroll/payslips` | Employee / HR Officer | View, filter, and download QuestPDF payslips and register reports. |
| `7003` | **Payroll Periods** | `/main/payroll/periods` | Payroll Officer | Create periods, lock date boundaries, and manage period status. |
| `7004` | **Salary Components** | `/main/payroll/salary-components` | HR Compensation Admin | Manage earnings, deductions, EPF/ETF applicability, and formulas. |
| `7005` | **Employee Salaries** | `/main/payroll/employee-salaries` | HR Compensation Admin | Assign base pay, recurring allowances, and review salary history. |
| `7006` | **Payroll Settings** | `/main/payroll/settings` | Payroll Administrator | Author, edit, and activate corporate payroll calculation configurations. |

### 9.2 Immutable Audit Trail (`dbo.usp_InsertAuditTrail`)
Every state change triggers an audit trail record capturing:
- `ActionType`: `INSERT`, `UPDATE`, `DELETE`, `STATUS_CHANGE`, `ACTIVATE`, or `CALCULATE`.
- `TableName` & `RecordID`: Explicit entity linkage.
- `OldValues` & `NewValues`: JSON delta recording before-and-after snapshots.
- `IPAddress` & `PerformedBy`: Derived strictly from authenticated session context.
- `Timestamp`: UTC database server clock.

---

## 10. Frequently Asked Questions (FAQ) & Troubleshooting

#### Q1: Why is the "Activate" button disabled on my new payroll configuration?
**Answer**: The system enforces an integrity gate. If your configuration references salary components that are inactive or missing, or if required fields are incomplete, `IsConfigurationReady` evaluates to `false`. Inspect the **Readiness Diagnostic Checklist** at the top of `/main/payroll/settings` to review and resolve the flagged warnings.

#### Q2: What happens if an employee has zero biometric logs for three days in a month?
**Answer**: The calculation engine inspects your active policy's `MissingAttendancePolicy`:
- If set to `ABSENT`, the engine marks 3 unpaid absence days and prorates basic pay according to your `UnpaidLeaveCalculationPolicy`.
- If set to `HALF_DAY`, it deducts 1.5 days worth of hours.
- If set to `BLOCK`, batch calculation halts with an error until an attendance correction or approved leave is recorded.

#### Q3: Can an employee cancel a leave request after payroll has been calculated?
**Answer**: If the payroll period is in `PROCESSING`, `REVIEWED`, or `FINALIZED` status, cancellation requests are **strictly blocked** by stored procedure `dbo.SubmitLeaveCancellationRequest`. If a leave must be rectified, the payroll administrator must reset the period status or process a manual adjustment in the subsequent payroll cycle.

#### Q4: Why is an overtime salary component required when the overtime multiplier is set?
**Answer**: In double-entry payroll accounting, every payment must be credited to an authorized ledger item. The overtime calculation engine cannot disburse money without a designated `EARNING` component code to record the transaction on payslips and reports.

---

*End of Operations Manual.*
