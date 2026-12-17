create table dbo.AuditTrail
(
    AuditId         bigint identity
        primary key,
    TableName       nvarchar(100)                      not null,
    RecordId        nvarchar(100),
    ActionType      varchar(20)                        not null,
    OldValues       nvarchar(max),
    NewValues       nvarchar(max),
    AffectedColumns nvarchar(max),
    Module          nvarchar(100),
    Narration       nvarchar(max),
    UserId          nvarchar(100),
    UserRole        nvarchar(100),
    IPAddress       varchar(50),
    UserAgent       nvarchar(500),
    TimestampUtc    datetime2 default sysutcdatetime() not null
)
go

create index IX_AuditTrail_TableDate
    on dbo.AuditTrail (TableName asc, TimestampUtc desc)
go

create index IX_AuditTrail_UserDate
    on dbo.AuditTrail (UserId asc, TimestampUtc desc)
go

create table dbo.ClientTitle
(
    TitleID          int identity
        primary key,
    TitleDescription nvarchar(50)               not null,
    IsActive         bit      default 1         not null,
    CreatedDate      datetime default getdate() not null,
    CreatedBy        nvarchar(100),
    UpdatedDate      datetime,
    UpdatedBy        nvarchar(100)
)
go

create table dbo.ErrorLog
(
    ErrorLogID     bigint identity
        primary key,
    Module         nvarchar(100),
    ProcName       nvarchar(256),
    ErrorNumber    int,
    ErrorSeverity  int,
    ErrorState     int,
    ErrorLine      int,
    ErrorMessage   nvarchar(max),
    ErrorProcedure nvarchar(256),
    UserID         nvarchar(100),
    IPAddress      varchar(50),
    CreatedDate    datetime2 default sysutcdatetime() not null,
    ErrorDate      datetime
)
go

create table dbo.GP_AccessList
(
    AccessID      int           not null
        primary key,
    ModuleID      int           not null,
    ModuleName    nvarchar(100) not null,
    FunctionName  nvarchar(200) not null,
    NavigationURL nvarchar(500),
    MenuID        int,
    DisplayOrder  int default 1 not null,
    SubMenuID     int,
    IsActive      bit default 1 not null,
    ErrorDate     int
)
go

create table dbo.GP_AttendanceCorrections
(
    AttendanceCorrectionID bigint identity
        primary key,
    AttendanceRecordID     bigint                          not null,
    EmployeeID             int                             not null,
    RequestedCheckIn       datetime2(0),
    RequestedCheckOut      datetime2(0),
    Reason                 nvarchar(1000)                  not null,
    RequestStatus          nvarchar(50) default N'Pending' not null,
    ApproverEmployeeID     int,
    ApproverLoginID        nvarchar(50),
    ApprovalComments       nvarchar(1000),
    DecisionDate           datetime,
    RequestedDate          datetime     default getdate()  not null,
    IsActive               bit          default 1          not null,
    CreatedBy              nvarchar(100),
    UpdatedDate            datetime,
    UpdatedBy              nvarchar(100)
)
go

create index IX_GP_AttendanceCorrections_RecordStatus
    on dbo.GP_AttendanceCorrections (AttendanceRecordID, RequestStatus)
go

create table dbo.GP_AttendanceRecords
(
    AttendanceRecordID    bigint identity
        primary key,
    EmployeeID            int                             not null,
    AttendanceDate        date                            not null,
    ShiftID               int,
    FirstCheckIn          datetime2(0),
    LastCheckOut          datetime2(0),
    WorkedMinutes         int          default 0          not null,
    LateMinutes           int          default 0          not null,
    EarlyDepartureMinutes int          default 0          not null,
    OvertimeMinutes       int          default 0          not null,
    AttendanceStatus      nvarchar(50) default N'Pending' not null,
    LeaveRequestID        bigint,
    IsManualEntry         bit          default 0          not null,
    ProcessingStatus      nvarchar(50),
    Remarks               nvarchar(1000),
    IsFinalized           bit          default 0          not null,
    CreatedDate           datetime     default getdate()  not null,
    CreatedBy             nvarchar(100),
    UpdatedDate           datetime,
    UpdatedBy             nvarchar(100)
)
go

create index IX_GP_AttendanceRecords_EmployeeDate
    on dbo.GP_AttendanceRecords (EmployeeID, AttendanceDate)
go

create index IX_GP_AttendanceRecords_StatusDate
    on dbo.GP_AttendanceRecords (AttendanceStatus, AttendanceDate)
go

create table dbo.GP_BiometricLogs
(
    BiometricLogID        bigint identity
        primary key,
    SourceRecordID        nvarchar(150),
    BiometricEmployeeCode nvarchar(100)              not null,
    PunchTime             datetime2(0)               not null,
    PunchType             nvarchar(30),
    DeviceID              nvarchar(100),
    DeviceName            nvarchar(200),
    LocationName          nvarchar(200),
    VerificationMethod    nvarchar(50),
    RawData               nvarchar(max),
    IsProcessed           bit      default 0         not null,
    ProcessingMessage     nvarchar(1000),
    ImportedDate          datetime default getdate() not null
)
go

create index IX_GP_BiometricLogs_EmployeePunch
    on dbo.GP_BiometricLogs (BiometricEmployeeCode, PunchTime)
go

create index IX_GP_BiometricLogs_Processing
    on dbo.GP_BiometricLogs (IsProcessed, ImportedDate)
go

create table dbo.GP_Departments
(
    DepartmentID       int identity
        primary key,
    DepartmentCode     nvarchar(50)               not null,
    DepartmentName     nvarchar(200)              not null,
    Description        nvarchar(500),
    ManagerEmployeeID  int,
    IsActive           bit      default 1         not null,
    CreatedDate        datetime default getdate() not null,
    CreatedBy          nvarchar(100),
    UpdatedDate        datetime,
    UpdatedBy          nvarchar(100),
    ParentDepartmentID int,
    DepartmentHeadID   int
)
go

create index IX_GP_Departments_Name
    on dbo.GP_Departments (DepartmentName)
go

create index IX_GP_Departments_Code
    on dbo.GP_Departments (DepartmentCode)
go

create index IX_GP_Departments_Parent
    on dbo.GP_Departments (ParentDepartmentID)
go

create index IX_GP_Departments_Head
    on dbo.GP_Departments (DepartmentHeadID)
go

create index IX_GP_Departments_IsActive
    on dbo.GP_Departments (IsActive)
go

create table dbo.GP_Designations
(
    DesignationID   int identity
        primary key,
    DesignationCode nvarchar(50),
    DesignationName nvarchar(200)                        not null,
    DepartmentID    int,
    Description     nvarchar(500),
    IsActive        bit      default 1                   not null,
    CreatedDate     datetime default getdate()           not null,
    CreatedBy       nvarchar(100),
    UpdatedDate     datetime,
    UpdatedBy       nvarchar(100),
    JobLevelID      int
        constraint DF_GP_Designations_JobLevelID default 1,
    JobLevel        int
        constraint DF_GP_Designations_JobLevel default 1 not null
)
go

create index IX_GP_Designations_Department
    on dbo.GP_Designations (DepartmentID, DesignationName)
go

create index IX_GP_Designations_Code
    on dbo.GP_Designations (DesignationCode)
    where [DesignationCode] IS NOT NULL
go

create index IX_GP_Designations_Department_Active
    on dbo.GP_Designations (DepartmentID, IsActive)
go

create index IX_GP_Designations_JobLevel_Active
    on dbo.GP_Designations (JobLevelID, IsActive)
go

create table dbo.GP_EmployeeLeaveBalances
(
    LeaveBalanceID       bigint identity
        primary key,
    EmployeeID           int                              not null,
    LeaveTypeID          int                              not null,
    LeaveYear            int                              not null,
    AllocatedDays        decimal(10, 2) default 0         not null,
    CarriedDays          decimal(10, 2) default 0         not null,
    UsedDays             decimal(10, 2) default 0         not null,
    PendingDays          decimal(10, 2) default 0         not null,
    AdjustedDays         decimal(10, 2) default 0         not null,
    IsActive             bit            default 1         not null,
    CreatedDate          datetime       default getdate() not null,
    CreatedBy            nvarchar(100),
    UpdatedDate          datetime,
    UpdatedBy            nvarchar(100),
    LastAdjustmentReason nvarchar(500),
    LastAdjustmentDate   datetime
)
go

create index IX_GP_EmployeeLeaveBalances_EmployeeYear
    on dbo.GP_EmployeeLeaveBalances (EmployeeID, LeaveYear, LeaveTypeID)
go

create unique index UX_GP_EmployeeLeaveBalances_Emp_Type_Year
    on dbo.GP_EmployeeLeaveBalances (EmployeeID, LeaveTypeID, LeaveYear)
go

create index IX_GP_EmployeeLeaveBalances_Year_Active
    on dbo.GP_EmployeeLeaveBalances (LeaveYear, IsActive) include (EmployeeID, LeaveTypeID, AllocatedDays, CarriedDays,
                                                                   UsedDays, PendingDays, AdjustedDays)
go

create index IX_GP_EmployeeLeaveBalances_Employee_Year
    on dbo.GP_EmployeeLeaveBalances (EmployeeID, LeaveYear)
go

create index IX_GP_EmployeeLeaveBalances_LeaveType
    on dbo.GP_EmployeeLeaveBalances (LeaveTypeID)
go

create table dbo.GP_EmployeeSalaryHistory
(
    SalaryHistoryID bigint identity
        primary key,
    EmployeeID      int                            not null,
    BasicSalary     decimal(18, 2)                 not null,
    CurrencyCode    nvarchar(10) default N'LKR'    not null,
    EffectiveFrom   date                           not null,
    EffectiveTo     date,
    IsCurrent       bit          default 1         not null,
    Remarks         nvarchar(500),
    CreatedDate     datetime     default getdate() not null,
    CreatedBy       nvarchar(100),
    UpdatedDate     datetime,
    UpdatedBy       nvarchar(100)
)
go

create index IX_GP_EmployeeSalaryHistory_Employee
    on dbo.GP_EmployeeSalaryHistory (EmployeeID, EffectiveFrom, IsCurrent)
go

create table dbo.GP_EmployeeShiftAssignments
(
    ShiftAssignmentID bigint identity
        primary key,
    EmployeeID        int                        not null,
    ShiftID           int                        not null,
    EffectiveFrom     date                       not null,
    EffectiveTo       date,
    IsActive          bit      default 1         not null,
    CreatedDate       datetime default getdate() not null,
    CreatedBy         nvarchar(100),
    UpdatedDate       datetime,
    UpdatedBy         nvarchar(100)
)
go

create index IX_GP_EmployeeShiftAssignments_Employee
    on dbo.GP_EmployeeShiftAssignments (EmployeeID, EffectiveFrom, EffectiveTo)
go

create table dbo.GP_Employees
(
    EmployeeID            int identity
        primary key,
    EmployeeNumber        nvarchar(50)                   not null,
    LoginID               nvarchar(50),
    BiometricEmployeeCode nvarchar(100),
    FirstName             nvarchar(150)                  not null,
    LastName              nvarchar(150),
    DisplayName           nvarchar(300),
    NIC                   nvarchar(20),
    DateOfBirth           date,
    Gender                nvarchar(30),
    Email                 nvarchar(256),
    ContactNumber         nvarchar(20),
    Address               nvarchar(500),
    DepartmentID          int,
    DesignationID         int,
    ManagerEmployeeID     int,
    EmploymentType        nvarchar(50),
    HireDate              date,
    TerminationDate       date,
    EmploymentStatus      nvarchar(50) default N'Active' not null,
    IsActive              bit          default 1         not null,
    CreatedDate           datetime     default getdate() not null,
    CreatedBy             nvarchar(100),
    UpdatedDate           datetime,
    UpdatedBy             nvarchar(100)
)
go

create index IX_GP_Employees_EmployeeNumber
    on dbo.GP_Employees (EmployeeNumber)
go

create index IX_GP_Employees_Department
    on dbo.GP_Employees (DepartmentID, IsActive)
go

create index IX_GP_Employees_BiometricCode
    on dbo.GP_Employees (BiometricEmployeeCode)
go

create index IX_GP_Employees_LoginID
    on dbo.GP_Employees (LoginID)
    where [LoginID] IS NOT NULL
go

create index IX_GP_Employees_DepartmentID
    on dbo.GP_Employees (DepartmentID)
go

create index IX_GP_Employees_DesignationID
    on dbo.GP_Employees (DesignationID)
go

create index IX_GP_Employees_IsActive
    on dbo.GP_Employees (IsActive)
go

create table dbo.GP_Holidays
(
    HolidayID   int identity
        primary key,
    HolidayName nvarchar(200)              not null,
    HolidayDate date                       not null,
    HolidayType nvarchar(50),
    Description nvarchar(500),
    IsRecurring bit      default 0         not null,
    IsActive    bit      default 1         not null,
    CreatedDate datetime default getdate() not null,
    CreatedBy   nvarchar(100),
    UpdatedDate datetime,
    UpdatedBy   nvarchar(100)
)
go

create index IX_GP_Holidays_Date
    on dbo.GP_Holidays (HolidayDate, IsActive)
go

create table dbo.GP_JobLevels
(
    JobLevelID   int                        not null
        constraint PK_GP_JobLevels
            primary key,
    JobLevelCode nvarchar(20)               not null,
    JobLevelName nvarchar(100)              not null,
    Description  nvarchar(500),
    RankOrder    int      default 1         not null,
    IsActive     bit      default 1         not null,
    CreatedDate  datetime default getdate() not null,
    CreatedBy    nvarchar(100)
)
go

create table dbo.GP_LeaveBalanceAdjustments
(
    AdjustmentID           bigint identity
        constraint PK_GP_LeaveBalanceAdjustments
            primary key,
    LeaveBalanceID         bigint                                              not null,
    EmployeeID             int                                                 not null,
    LeaveTypeID            int                                                 not null,
    LeaveYear              int                                                 not null,
    PreviousAdjustmentDays decimal(10, 2)                                      not null,
    AdjustmentDays         decimal(10, 2)                                      not null,
    NewAdjustmentDays      decimal(10, 2)                                      not null,
    Reason                 nvarchar(500)                                       not null,
    CreatedDate            datetime
        constraint DF_GP_LeaveBalanceAdjustments_CreatedDate default getdate() not null,
    CreatedBy              nvarchar(200)
)
go

create index IX_GP_LeaveBalanceAdjustments_BalanceID
    on dbo.GP_LeaveBalanceAdjustments (LeaveBalanceID)
go

create index IX_GP_LeaveBalanceAdjustments_Emp_Year
    on dbo.GP_LeaveBalanceAdjustments (EmployeeID, LeaveYear)
go

create table dbo.GP_LeaveCancellationRequests
(
    CancellationRequestID bigint identity
        constraint PK_GP_LeaveCancellationRequests
            primary key,
    LeaveRequestID        bigint                           not null,
    EmployeeID            int                              not null,
    CancellationReason    nvarchar(1000)                   not null,
    RequestDate           datetime
        constraint DF_GP_LCR_RequestDate default getdate() not null,
    CancellationStatus    nvarchar(50)
        constraint DF_GP_LCR_Status default N'PENDING'     not null,
    ReviewedBy            nvarchar(100),
    ReviewedDate          datetime,
    ReviewerRemarks       nvarchar(1000),
    IPAddress             varchar(50),
    UserAgent             nvarchar(255),
    IsActive              bit
        constraint DF_GP_LCR_IsActive default 1            not null,
    CreatedDate           datetime
        constraint DF_GP_LCR_CreatedDate default getdate() not null,
    CreatedBy             nvarchar(100),
    UpdatedDate           datetime,
    UpdatedBy             nvarchar(100)
)
go

create unique index UQ_GP_LeaveCancellationRequests_Pending
    on dbo.GP_LeaveCancellationRequests (LeaveRequestID)
    where [CancellationStatus] = N'PENDING' AND [IsActive] = 1
go

create index IX_GP_LeaveCancellationRequests_Employee
    on dbo.GP_LeaveCancellationRequests (EmployeeID asc, CancellationStatus asc, RequestDate desc)
go

create index IX_GP_LeaveCancellationRequests_Status_Date
    on dbo.GP_LeaveCancellationRequests (CancellationStatus asc, RequestDate desc) include (LeaveRequestID, EmployeeID, ReviewedBy, ReviewedDate)
go

create table dbo.GP_LeaveRequestApprovals
(
    LeaveApprovalID       bigint identity
        primary key,
    LeaveRequestID        bigint                          not null,
    ApprovalLevel         int                             not null,
    ApproverEmployeeID    int,
    ApproverLoginID       nvarchar(50),
    Decision              nvarchar(50) default N'Pending' not null,
    Comments              nvarchar(1000),
    DecisionDate          datetime,
    IsActive              bit          default 1          not null,
    CreatedDate           datetime     default getdate()  not null,
    CreatedBy             nvarchar(100),
    UpdatedDate           datetime,
    UpdatedBy             nvarchar(100),
    ApprovalCycle         int
        constraint DF_GP_LRA_ApprovalCycle default 1      not null,
    ApproverRole          nvarchar(100),
    PreviousRequestStatus nvarchar(50),
    NewRequestStatus      nvarchar(50),
    IPAddress             varchar(50),
    UserAgent             nvarchar(255)
)
go

create index IX_GP_LeaveRequestApprovals_Request
    on dbo.GP_LeaveRequestApprovals (LeaveRequestID, ApprovalLevel, Decision)
go

create index IX_GP_LeaveRequestApprovals_Request_Date
    on dbo.GP_LeaveRequestApprovals (LeaveRequestID asc, ApprovalLevel asc, DecisionDate desc)
go

create unique index UQ_GP_LeaveRequestApprovals_Cycle
    on dbo.GP_LeaveRequestApprovals (LeaveRequestID, ApprovalLevel, ApprovalCycle)
    where [IsActive] = 1
go

create table dbo.GP_LeaveRequests
(
    LeaveRequestID         bigint identity
        primary key,
    RequestNumber          nvarchar(50),
    EmployeeID             int                                     not null,
    LeaveTypeID            int                                     not null,
    StartDate              date                                    not null,
    EndDate                date                                    not null,
    RequestedDays          decimal(10, 2)                          not null,
    IsHalfDay              bit          default 0                  not null,
    HalfDayPeriod          nvarchar(20),
    Reason                 nvarchar(1000),
    AttachmentPath         nvarchar(1000),
    RequestStatus          nvarchar(50) default N'Pending'         not null,
    CurrentApprovalLevel   int          default 1                  not null,
    SubmittedDate          datetime     default getdate()          not null,
    CancelledDate          datetime,
    IsActive               bit          default 1                  not null,
    CreatedDate            datetime     default getdate()          not null,
    CreatedBy              nvarchar(100),
    UpdatedDate            datetime,
    UpdatedBy              nvarchar(100),
    LeaveYear              int,
    DayType                nvarchar(20)
        constraint DF_GP_LeaveRequests_DayType default N'FULL_DAY' not null,
    LeaveReason            nvarchar(1000),
    SupportingDocumentPath nvarchar(1000),
    CancellationReason     nvarchar(500)
)
go

create index IX_GP_LeaveRequests_EmployeeStatus
    on dbo.GP_LeaveRequests (EmployeeID, RequestStatus, StartDate)
go

create index IX_GP_LeaveRequests_Employee_Status
    on dbo.GP_LeaveRequests (EmployeeID, RequestStatus, StartDate, EndDate) include (LeaveTypeID, RequestedDays, DayType)
go

create index IX_GP_LeaveRequests_Year_Type
    on dbo.GP_LeaveRequests (LeaveYear, LeaveTypeID, RequestStatus)
go

create unique index UQ_GP_LeaveRequests_RequestNumber
    on dbo.GP_LeaveRequests (RequestNumber)
    where [RequestNumber] IS NOT NULL
go

create table dbo.GP_LeaveTypes
(
    LeaveTypeID       int identity
        primary key,
    LeaveTypeCode     nvarchar(50),
    LeaveTypeName     nvarchar(150)                             not null,
    DefaultDays       decimal(10, 2) default 0                  not null,
    IsPaid            bit            default 1                  not null,
    RequiresDocument  bit            default 0                  not null,
    AllowHalfDay      bit            default 1                  not null,
    CarryForwardDays  decimal(10, 2) default 0                  not null,
    Description       nvarchar(500),
    IsActive          bit            default 1                  not null,
    CreatedDate       datetime       default getdate()          not null,
    CreatedBy         nvarchar(100),
    UpdatedDate       datetime,
    UpdatedBy         nvarchar(100),
    AllowCarryForward bit
        constraint DF_GP_LeaveTypes_AllowCarryForward default 0 not null
)
go

create index IX_GP_LeaveTypes_Code
    on dbo.GP_LeaveTypes (LeaveTypeCode)
    where [LeaveTypeCode] IS NOT NULL
go

create index IX_GP_LeaveTypes_Active
    on dbo.GP_LeaveTypes (IsActive, LeaveTypeName)
go

create table dbo.GP_Notifications
(
    NotificationID   bigint identity
        primary key,
    LoginID          nvarchar(50),
    EmployeeID       int,
    NotificationType nvarchar(100),
    Title            nvarchar(300)              not null,
    Message          nvarchar(max)              not null,
    ReferenceType    nvarchar(100),
    ReferenceID      nvarchar(100),
    NavigationURL    nvarchar(500),
    IsRead           bit      default 0         not null,
    ReadDate         datetime,
    IsEmailSent      bit      default 0         not null,
    EmailSentDate    datetime,
    IsActive         bit      default 1         not null,
    CreatedDate      datetime default getdate() not null,
    CreatedBy        nvarchar(100)
)
go

create index IX_GP_Notifications_UserRead
    on dbo.GP_Notifications (LoginID asc, IsRead asc, CreatedDate desc)
go

create table dbo.GP_PayrollItems
(
    PayrollItemID   bigint identity
        primary key,
    PayrollRecordID bigint                           not null,
    ItemType        nvarchar(50)                     not null,
    ItemCode        nvarchar(50),
    ItemName        nvarchar(200)                    not null,
    Quantity        decimal(18, 4),
    Rate            decimal(18, 4),
    Amount          decimal(18, 2) default 0         not null,
    Remarks         nvarchar(500),
    IsActive        bit            default 1         not null,
    CreatedDate     datetime       default getdate() not null,
    CreatedBy       nvarchar(100),
    UpdatedDate     datetime,
    UpdatedBy       nvarchar(100)
)
go

create index IX_GP_PayrollItems_Record
    on dbo.GP_PayrollItems (PayrollRecordID, ItemType)
go

create table dbo.GP_PayrollPeriods
(
    PayrollPeriodID int identity
        primary key,
    PeriodName      nvarchar(100)                  not null,
    PayrollYear     int                            not null,
    PayrollMonth    int                            not null,
    StartDate       date                           not null,
    EndDate         date                           not null,
    PaymentDate     date,
    PeriodStatus    nvarchar(50) default N'Draft'  not null,
    ProcessedDate   datetime,
    ApprovedDate    datetime,
    ApprovedBy      nvarchar(100),
    IsActive        bit          default 1         not null,
    CreatedDate     datetime     default getdate() not null,
    CreatedBy       nvarchar(100),
    UpdatedDate     datetime,
    UpdatedBy       nvarchar(100)
)
go

create index IX_GP_PayrollPeriods_YearMonth
    on dbo.GP_PayrollPeriods (PayrollYear, PayrollMonth)
go

create table dbo.GP_PayrollRecords
(
    PayrollRecordID bigint identity
        primary key,
    PayrollPeriodID int                              not null,
    EmployeeID      int                              not null,
    SalaryHistoryID bigint,
    BasicSalary     decimal(18, 2) default 0         not null,
    WorkedDays      decimal(10, 2) default 0         not null,
    LeaveDays       decimal(10, 2) default 0         not null,
    UnpaidLeaveDays decimal(10, 2) default 0         not null,
    OvertimeMinutes int            default 0         not null,
    OvertimeAmount  decimal(18, 2) default 0         not null,
    AllowanceTotal  decimal(18, 2) default 0         not null,
    DeductionTotal  decimal(18, 2) default 0         not null,
    GrossSalary     decimal(18, 2) default 0         not null,
    NetSalary       decimal(18, 2) default 0         not null,
    PayrollStatus   nvarchar(50)   default N'Draft'  not null,
    PayslipNumber   nvarchar(100),
    PayslipPath     nvarchar(1000),
    IsFinalized     bit            default 0         not null,
    FinalizedDate   datetime,
    CreatedDate     datetime       default getdate() not null,
    CreatedBy       nvarchar(100),
    UpdatedDate     datetime,
    UpdatedBy       nvarchar(100)
)
go

create index IX_GP_PayrollRecords_PeriodEmployee
    on dbo.GP_PayrollRecords (PayrollPeriodID, EmployeeID)
go

create table dbo.GP_RoleWiseUsers
(
    RoleWiseUserID bigint identity
        primary key,
    RoleID         int                        not null,
    UserID         nvarchar(50)               not null,
    IsActive       bit      default 1         not null,
    AddedBy        nvarchar(100),
    AddedDate      datetime default getdate() not null,
    UpdatedBy      nvarchar(100),
    UpdatedDate    datetime
)
go

create index IX_GP_RoleWiseUsers_RoleUser
    on dbo.GP_RoleWiseUsers (RoleID, UserID)
go

create table dbo.GP_UserRoles
(
    RoleID      int identity
        primary key,
    RoleName    nvarchar(200)              not null,
    Description nvarchar(500),
    IsActive    bit      default 1         not null,
    CreatedDate datetime default getdate() not null,
    CreatedBy   nvarchar(100),
    UpdatedDate datetime,
    UpdatedBy   nvarchar(100)
)
go

create index IX_GP_UserRoles_RoleName
    on dbo.GP_UserRoles (RoleName)
go

create table dbo.GP_UserSpecificAccess
(
    LoginID   nvarchar(50)               not null,
    AccessID  int                        not null,
    IsActive  bit      default 1         not null,
    AddedBy   nvarchar(100),
    AddedDate datetime default getdate() not null,
    constraint PK_GP_UserSpecificAccess
        primary key (LoginID, AccessID)
)
go

create table dbo.GP_Users
(
    LoginID                 nvarchar(50)               not null
        primary key,
    UserName                nvarchar(256)              not null,
    FullName                varchar(300),
    UserTitle               int,
    NIC                     varchar(20),
    DisplayName             varchar(150),
    ContactNumber           nvarchar(20),
    Email                   nvarchar(256),
    PasswordHash            nvarchar(500)              not null,
    FailedLoginAttemptCount int      default 0         not null,
    LastFailedLoginDate     datetime,
    IsLockedOut             bit      default 0         not null,
    IsLockedPermanently     bit      default 0         not null,
    PermanentlyLockedDate   datetime,
    LoginMessage            nvarchar(500),
    LastLoginDate           datetime,
    LastPasswordChangedDate datetime,
    IsPwdChanged            smallint default 0         not null,
    IsActive                bit      default 1         not null,
    CreatedAt               datetime default getdate() not null,
    CreatedBy               nvarchar(100),
    UpdatedAt               datetime,
    UpdatedBy               nvarchar(100)
)
go

create index IX_GP_Users_UserName
    on dbo.GP_Users (UserName)
go

create index IX_GP_Users_Email
    on dbo.GP_Users (Email)
go

create table dbo.GP_WorkShifts
(
    ShiftID            int identity
        primary key,
    ShiftCode          nvarchar(50),
    ShiftName          nvarchar(150)              not null,
    StartTime          time(0)                    not null,
    EndTime            time(0)                    not null,
    BreakMinutes       int      default 0         not null,
    GracePeriodMinutes int      default 0         not null,
    MinimumWorkMinutes int,
    IsNightShift       bit      default 0         not null,
    IsActive           bit      default 1         not null,
    CreatedDate        datetime default getdate() not null,
    CreatedBy          nvarchar(100),
    UpdatedDate        datetime,
    UpdatedBy          nvarchar(100)
)
go

create table dbo.RoleWiseMenuAccess
(
    RoleID      int                        not null,
    AccessID    int                        not null,
    IsActive    bit      default 1         not null,
    AddedBy     nvarchar(100),
    AddedDate   datetime default getdate() not null,
    UpdatedBy   nvarchar(100),
    UpdatedDate datetime,
    constraint PK_RoleWiseMenuAccess
        primary key (RoleID, AccessID)
)
go

