import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { createRequire } from "node:module";

const frontendDir = path.resolve(import.meta.dirname, "..");
const outDir = fs.mkdtempSync(path.join(os.tmpdir(), "my-corrections-"));

try {
  execFileSync(
    "npx",
    [
      "tsc",
      "--module",
      "commonjs",
      "--target",
      "es2020",
      "--esModuleInterop",
      "--skipLibCheck",
      "--outDir",
      outDir,
      "src/utils/attendanceCorrectionMappers.ts",
    ],
    { cwd: frontendDir, stdio: "pipe" }
  );

  const require = createRequire(import.meta.url);
  const {
    normalizeCorrectableAttendancePayload,
    normalizeCorrectionRequestsPayload,
    normalizeApprovalQueuePayload,
    normalizeApprovalDetailsPayload,
    getApprovalStageDecisionInfo,
  } = require(path.join(outDir, "attendanceCorrectionMappers.js"));

  // 1. Valid PascalCase ExpandoObject response (eligible, finalized, and pending correction rows)
  const validRes = normalizeCorrectableAttendancePayload({
    success: true,
    data: [
      {
        AttendanceRecordID: 901,
        EmployeeID: 2,
        AttendanceDate: "2026-12-09T00:00:00",
        ShiftID: 4,
        ShiftCode: "STD_123",
        ShiftName: "St Morning Shift",
        ShiftStartTime: "08:30:00",
        ShiftEndTime: "17:00:00",
        FirstCheckIn: "2026-12-09T08:35:00",
        LastCheckOut: "2026-12-09T17:10:00",
        WorkedMinutes: 455,
        LateMinutes: 5,
        EarlyDepartureMinutes: 0,
        OvertimeMinutes: 10,
        AttendanceStatus: "PRESENT",
        ProcessingStatus: "PROCESSED",
        IsFinalized: false,
        HasPendingCorrection: 0,
        PendingCorrectionID: null,
        PendingRequestNumber: null,
        PendingRequestStatus: null,
      },
      {
        AttendanceRecordID: 902,
        EmployeeID: 2,
        AttendanceDate: "2026-12-08T00:00:00",
        ShiftID: 4,
        ShiftCode: "STD_123",
        ShiftName: "St Morning Shift",
        WorkedMinutes: 480,
        AttendanceStatus: "PRESENT",
        IsFinalized: true,
        HasPendingCorrection: 0,
      },
      {
        AttendanceRecordID: 903,
        EmployeeID: 2,
        AttendanceDate: "2026-12-07T00:00:00",
        ShiftID: 4,
        ShiftCode: "STD_123",
        ShiftName: "St Morning Shift",
        WorkedMinutes: 0,
        AttendanceStatus: "ABSENT",
        IsFinalized: false,
        HasPendingCorrection: 1,
        PendingCorrectionID: 44,
        PendingRequestNumber: "CORR-2026-044",
        PendingRequestStatus: "PENDING_MANAGER",
      },
    ],
  });
  assert.equal(validRes.errorMessage, null);
  assert.equal(validRes.malformedCount, 0);
  assert.equal(validRes.records.length, 3);

  const r1 = validRes.records[0];
  assert.equal(r1.attendanceRecordID, 901);
  assert.equal(r1.attendanceDate, "2026-12-09T00:00:00");
  assert.equal(r1.shiftCode, "STD_123");
  assert.equal(r1.workedMinutes, 455);
  assert.equal(r1.attendanceStatus, "PRESENT");
  assert.equal(r1.isEligibleForCorrection, true);
  assert.equal(r1.ineligibilityReason, null);

  const r2 = validRes.records[1];
  assert.equal(r2.isEligibleForCorrection, false);
  assert.equal(r2.ineligibilityReason, "Finalized for payroll");

  const r3 = validRes.records[2];
  assert.equal(r3.isEligibleForCorrection, false);
  assert.equal(r3.activeRequestNumber, "CORR-2026-044");
  assert.match(r3.ineligibilityReason, /CORR-2026-044/);

  // 2. All malformed rows -> treated as incomplete-data error, never labeled "Locked"
  const malformedOnly = normalizeCorrectableAttendancePayload({
    success: true,
    data: [{ Foo: "bar" }, { AttendanceRecordID: 0, AttendanceDate: "" }],
  });
  assert.equal(malformedOnly.records.length, 0);
  assert.equal(malformedOnly.malformedCount, 2);
  assert.match(malformedOnly.errorMessage, /incomplete attendance record/i);

  // 3. API failure / unlinked employee error
  const failed = normalizeCorrectableAttendancePayload({
    success: false,
    message: "No active employee profile is linked to this account.",
  });
  assert.equal(failed.records.length, 0);
  assert.equal(failed.errorMessage, "No active employee profile is linked to this account.");

  // 4. GetMyAttendanceCorrectionRequests PascalCase mapping
  const reqRes = normalizeCorrectionRequestsPayload({
    success: true,
    data: [
      {
        AttendanceCorrectionID: 44,
        CorrectionRequestNumber: "CORR-2026-044",
        AttendanceRecordID: 903,
        EmployeeID: 2,
        AttendanceDate: "2026-12-07T00:00:00",
        CorrectionType: "CHECK_IN_AND_OUT",
        ReasonCode: "MISSED_PUNCH",
        EmployeeReason: "Biometric scanner offline",
        RequestStatus: "PENDING_MANAGER",
        CurrentApprovalLevel: "MANAGER",
        ManagerName: "A. Silva",
        HRApproverName: null,
        AttendanceRecordIsFinalized: false,
        RequestedDate: "2026-12-08T10:00:00",
      },
    ],
  });
  assert.equal(reqRes.errorMessage, null);
  assert.equal(reqRes.requests.length, 1);
  assert.equal(reqRes.requests[0].correctionStatus, "PENDING_MANAGER");
  assert.equal(reqRes.requests[0].managerEmployeeName, "A. Silva");
  assert.equal(reqRes.requests[0].employeeReason, "Biometric scanner offline");

  // 5. GetAttendanceCorrectionApprovalQueue PascalCase mapping (HR Final Queue)
  const queueRes = normalizeApprovalQueuePayload({
    success: true,
    data: [
      {
        AttendanceCorrectionID: 88,
        CorrectionRequestNumber: "CORR-2026-088",
        AttendanceRecordID: 901,
        EmployeeID: 2,
        EmployeeNumber: "EMP00002",
        EmployeeName: "N. Perera",
        DepartmentName: "Administration",
        AttendanceDate: "2026-12-09T00:00:00",
        ShiftCode: "STD_123",
        ShiftName: "St Morning Shift",
        CorrectionType: "CHECK_IN_AND_OUT",
        OriginalCheckIn: "2026-12-09T08:45:00",
        OriginalCheckOut: null,
        RequestedCheckIn: "2026-12-09T08:30:00",
        RequestedCheckOut: "2026-12-09T17:00:00",
        ReasonCode: "MISSED_PUNCH",
        EmployeeReason: "Forgot to punch out",
        RequestStatus: "PENDING_HR",
        CurrentApprovalLevel: "2",
        ManagerName: "A. Silva",
        ManagerDecision: "APPROVED",
        IsFinalized: false,
        RequestedDate: "2026-12-09T10:00:00",
      },
    ],
  });
  assert.equal(queueRes.errorMessage, null);
  assert.equal(queueRes.items.length, 1);
  assert.equal(queueRes.items[0].correctionRequestNumber, "CORR-2026-088");
  assert.equal(queueRes.items[0].employeeName, "N. Perera");
  assert.equal(queueRes.items[0].correctionStatus, "PENDING_HR");
  assert.equal(queueRes.items[0].shiftCode, "STD_123");

  // 6. Malformed queue rows rejected instead of showing "Unknown" placeholders
  const malformedQueue = normalizeApprovalQueuePayload({
    success: true,
    data: [{ Foo: "bar" }],
  });
  assert.equal(malformedQueue.items.length, 0);
  assert.match(malformedQueue.errorMessage, /incomplete approval queue record/i);

  // 7. GetAttendanceCorrectionApprovalDetails PascalCase mapping (details + punches + history)
  const detailsRes = normalizeApprovalDetailsPayload(
    {
      success: true,
      data: {
        details: {
          AttendanceCorrectionID: 88,
          CorrectionRequestNumber: "CORR-2026-088",
          EmployeeName: "N. Perera",
          EmployeeNumber: "EMP00002",
          AttendanceDate: "2026-12-09T00:00:00",
          RequestStatus: "PENDING_HR",
          EmployeeReason: "Forgot to punch out",
        },
        punches: [
          {
            BiometricLogID: 501,
            PunchTime: "2026-12-09T08:45:00",
            PunchType: "CHECK_IN",
            DeviceID: "LOBBY_01",
            SourceRecordID: "BIO-501",
          },
        ],
        history: [
          {
            ApprovalID: 12,
            ApprovalLevel: 1,
            ApprovalLevelName: "Reporting Manager",
            ApproverName: "A. Silva",
            Decision: "APPROVED",
            Comments: "Verified",
            DecisionDate: "2026-12-09T11:00:00",
          },
        ],
      },
    },
    queueRes.items[0]
  );
  assert.ok(detailsRes);
  assert.equal(detailsRes.biometricPunches.length, 1);
  assert.equal(detailsRes.biometricPunches[0].punchDirection, "CHECK_IN");
  assert.equal(detailsRes.approvalHistory.length, 1);
  assert.equal(detailsRes.approvalHistory[0].approvalLevel, "Reporting Manager");
  assert.equal(detailsRes.approvalHistory[0].approverName, "A. Silva");

  // 8. Stage gating (APPLIED like ACR-2026-000009, PENDING_HR, PENDING_MANAGER, payroll locked)
  const appliedStage = getApprovalStageDecisionInfo(
    { ...queueRes.items[0], correctionStatus: "APPLIED", currentApprovalLevel: "0" },
    { hasManagerAccess: true, hasHRAccess: true }
  );
  assert.equal(appliedStage.canDecide, false);
  assert.equal(appliedStage.targetEndpoint, null);
  assert.match(appliedStage.readOnlyReason, /applied/i);

  const pendingHrStage = getApprovalStageDecisionInfo(
    { ...queueRes.items[0], correctionStatus: "PENDING_HR", currentApprovalLevel: "2" },
    { hasManagerAccess: false, hasHRAccess: true }
  );
  assert.equal(pendingHrStage.canDecide, true);
  assert.equal(pendingHrStage.targetEndpoint, "DecideAttendanceCorrectionHR");

  const pendingMgrStage = getApprovalStageDecisionInfo(
    { ...queueRes.items[0], correctionStatus: "PENDING_MANAGER", currentApprovalLevel: "1" },
    { hasManagerAccess: true, hasHRAccess: true }
  );
  assert.equal(pendingMgrStage.canDecide, true);
  assert.equal(pendingMgrStage.targetEndpoint, "DecideAttendanceCorrectionHR");

  const mgrWithoutHr = getApprovalStageDecisionInfo(
    { ...queueRes.items[0], correctionStatus: "PENDING_HR", currentApprovalLevel: "2" },
    { hasManagerAccess: true, hasHRAccess: false }
  );
  assert.equal(mgrWithoutHr.canDecide, false);
  assert.equal(mgrWithoutHr.targetEndpoint, null);

  const lockedStage = getApprovalStageDecisionInfo(
    { ...queueRes.items[0], correctionStatus: "PENDING_HR", isPayrollLocked: true },
    { hasManagerAccess: true, hasHRAccess: true }
  );
  assert.equal(lockedStage.canDecide, false);

  console.log("ALL MY CORRECTIONS & APPROVALS MAPPER TESTS PASSED (8/8 scenarios)");
} finally {
  fs.rmSync(outDir, { recursive: true, force: true });
}
