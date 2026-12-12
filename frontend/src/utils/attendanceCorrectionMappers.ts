// utils/attendanceCorrectionMappers.ts
// Normalizes and validates GetMyCorrectableAttendance and GetMyAttendanceCorrectionRequests
// responses across PascalCase ExpandoObject keys and camelCase DTO keys.

export interface NormalizedCorrectableAttendanceRecord {
  attendanceRecordID: number;
  attendanceDate: string;
  shiftID: number | null;
  shiftCode: string | null;
  shiftName: string | null;
  shiftStartTime: string | null;
  shiftEndTime: string | null;
  firstCheckIn: string | null;
  lastCheckOut: string | null;
  workedMinutes: number;
  lateMinutes: number;
  earlyDepartureMinutes: number;
  overtimeMinutes: number;
  attendanceStatus: string;
  processingStatus: string | null;
  isFinalized: boolean;
  isLockedPeriod: boolean;
  isEligibleForCorrection: boolean;
  ineligibilityReason: string | null;
  activeCorrectionID: number | null;
  activeRequestNumber: string | null;
  activeCorrectionStatus: string | null;
}

export interface NormalizedCorrectionRequestItem {
  attendanceCorrectionID: number;
  correctionRequestNumber: string;
  attendanceRecordID: number;
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  departmentName: string | null;
  attendanceDate: string;
  shiftCode: string | null;
  shiftName: string | null;
  shiftStartTime: string | null;
  shiftEndTime: string | null;
  correctionType: string;
  originalCheckIn: string | null;
  originalCheckOut: string | null;
  originalAttendanceStatus: string | null;
  requestedCheckIn: string | null;
  requestedCheckOut: string | null;
  requestedAttendanceStatus: string | null;
  reasonCode: string;
  employeeReason: string;
  currentApprovalLevel: string;
  correctionStatus: string;
  managerEmployeeName: string | null;
  managerDecision: string | null;
  managerDecisionDate: string | null;
  managerComments: string | null;
  hrEmployeeName: string | null;
  hrDecision: string | null;
  hrDecisionDate: string | null;
  hrComments: string | null;
  appliedDate: string | null;
  rejectionReason: string | null;
  returnReason: string | null;
  isPayrollLocked: boolean;
  createdDate: string;
}

export interface CorrectableAttendanceNormalizationResult {
  records: NormalizedCorrectableAttendanceRecord[];
  malformedCount: number;
  errorMessage: string | null;
}

function toSafeNumber(val: unknown, fallback = 0): number {
  if (val === null || val === undefined || val === "") return fallback;
  const n = Number(val);
  return Number.isFinite(n) ? n : fallback;
}

function toNullableNumber(val: unknown): number | null {
  if (val === null || val === undefined || val === "") return null;
  const n = Number(val);
  return Number.isFinite(n) ? n : null;
}

function toSafeBool(val: unknown, fallback = false): boolean {
  if (val === null || val === undefined) return fallback;
  if (typeof val === "boolean") return val;
  if (typeof val === "number") return val !== 0;
  if (typeof val === "string") return val.toLowerCase() === "true" || val === "1";
  return Boolean(val);
}

function toNullableString(val: unknown): string | null {
  if (val === null || val === undefined) return null;
  const s = String(val).trim();
  return s === "" ? null : s;
}

function deriveEligibility(params: {
  explicitEligible: unknown;
  explicitReason: string | null;
  isFinalized: boolean;
  isLockedPeriod: boolean;
  hasPendingCorrection: boolean;
  activeCorrectionID: number | null;
  activeRequestNumber: string | null;
  activeCorrectionStatus: string | null;
}): { isEligibleForCorrection: boolean; ineligibilityReason: string | null } {
  if (typeof params.explicitEligible === "boolean") {
    return {
      isEligibleForCorrection: params.explicitEligible,
      ineligibilityReason: params.explicitReason,
    };
  }

  if (params.isFinalized) {
    return {
      isEligibleForCorrection: false,
      ineligibilityReason: params.explicitReason || "Finalized for payroll",
    };
  }

  if (params.isLockedPeriod) {
    return {
      isEligibleForCorrection: false,
      ineligibilityReason: params.explicitReason || "Payroll period locked",
    };
  }

  if (params.hasPendingCorrection || (params.activeCorrectionID !== null && params.activeCorrectionID > 0)) {
    const reqPart = params.activeRequestNumber ? `#${params.activeRequestNumber}` : "pending request";
    const statusPart = params.activeCorrectionStatus ? ` (${params.activeCorrectionStatus})` : "";
    return {
      isEligibleForCorrection: false,
      ineligibilityReason: params.explicitReason || `Active correction ${reqPart}${statusPart}`,
    };
  }

  return {
    isEligibleForCorrection: true,
    ineligibilityReason: null,
  };
}

/**
 * Normalizes `GET /api/AttendanceCorrection/GetMyCorrectableAttendance` responses.
 * Rejects/flags malformed rows missing `AttendanceRecordID` or `AttendanceDate` instead of showing them as "Locked".
 */
export function normalizeCorrectableAttendancePayload(rawJson: unknown): CorrectableAttendanceNormalizationResult {
  if (!rawJson || typeof rawJson !== "object" || Array.isArray(rawJson)) {
    return {
      records: [],
      malformedCount: 0,
      errorMessage: "Attendance correction data returned an unexpected response format.",
    };
  }

  const outer = rawJson as Record<string, unknown>;
  if (outer.success === false) {
    return {
      records: [],
      malformedCount: 0,
      errorMessage: toNullableString(outer.message) || "Failed to load correctable attendance records.",
    };
  }

  const rawList = Array.isArray(outer.data)
    ? outer.data
    : Array.isArray(outer.Data)
    ? outer.Data
    : null;

  if (!rawList) {
    return {
      records: [],
      malformedCount: 0,
      errorMessage: "Attendance correction response is missing the records list.",
    };
  }

  const records: NormalizedCorrectableAttendanceRecord[] = [];
  let malformedCount = 0;

  for (const item of rawList) {
    if (!item || typeof item !== "object" || Array.isArray(item)) {
      malformedCount++;
      continue;
    }

    const r = item as Record<string, unknown>;
    const attendanceRecordID = toSafeNumber(r.attendanceRecordID ?? r.AttendanceRecordID, 0);
    const attendanceDate = toNullableString(r.attendanceDate ?? r.AttendanceDate);

    if (attendanceRecordID <= 0 || !attendanceDate) {
      malformedCount++;
      continue;
    }

    const isFinalized = toSafeBool(r.isFinalized ?? r.IsFinalized, false);
    const isLockedPeriod = toSafeBool(r.isLockedPeriod ?? r.IsLockedPeriod, false);
    const hasPendingCorrection = toSafeBool(r.hasPendingCorrection ?? r.HasPendingCorrection, false);
    const activeCorrectionID = toNullableNumber(
      r.activeCorrectionID ?? r.ActiveCorrectionID ?? r.pendingCorrectionID ?? r.PendingCorrectionID
    );
    const activeRequestNumber = toNullableString(
      r.activeRequestNumber ?? r.ActiveRequestNumber ?? r.pendingRequestNumber ?? r.PendingRequestNumber
    );
    const activeCorrectionStatus = toNullableString(
      r.activeCorrectionStatus ?? r.ActiveCorrectionStatus ?? r.pendingRequestStatus ?? r.PendingRequestStatus
    );

    const eligibility = deriveEligibility({
      explicitEligible: r.isEligibleForCorrection ?? r.IsEligibleForCorrection,
      explicitReason: toNullableString(r.ineligibilityReason ?? r.IneligibilityReason),
      isFinalized,
      isLockedPeriod,
      hasPendingCorrection,
      activeCorrectionID,
      activeRequestNumber,
      activeCorrectionStatus,
    });

    records.push({
      attendanceRecordID,
      attendanceDate,
      shiftID: toNullableNumber(r.shiftID ?? r.ShiftID),
      shiftCode: toNullableString(r.shiftCode ?? r.ShiftCode),
      shiftName: toNullableString(r.shiftName ?? r.ShiftName),
      shiftStartTime: toNullableString(r.shiftStartTime ?? r.ShiftStartTime),
      shiftEndTime: toNullableString(r.shiftEndTime ?? r.ShiftEndTime),
      firstCheckIn: toNullableString(r.firstCheckIn ?? r.FirstCheckIn),
      lastCheckOut: toNullableString(r.lastCheckOut ?? r.LastCheckOut),
      workedMinutes: toSafeNumber(r.workedMinutes ?? r.WorkedMinutes, 0),
      lateMinutes: toSafeNumber(r.lateMinutes ?? r.LateMinutes, 0),
      earlyDepartureMinutes: toSafeNumber(r.earlyDepartureMinutes ?? r.EarlyDepartureMinutes, 0),
      overtimeMinutes: toSafeNumber(r.overtimeMinutes ?? r.OvertimeMinutes, 0),
      attendanceStatus: toNullableString(r.attendanceStatus ?? r.AttendanceStatus) || "UNKNOWN",
      processingStatus: toNullableString(r.processingStatus ?? r.ProcessingStatus),
      isFinalized,
      isLockedPeriod,
      isEligibleForCorrection: eligibility.isEligibleForCorrection,
      ineligibilityReason: eligibility.ineligibilityReason,
      activeCorrectionID,
      activeRequestNumber,
      activeCorrectionStatus,
    });
  }

  if (rawList.length > 0 && records.length === 0) {
    return {
      records: [],
      malformedCount,
      errorMessage: `Received ${rawList.length} incomplete attendance record(s) without valid IDs or dates.`,
    };
  }

  return {
    records,
    malformedCount,
    errorMessage:
      malformedCount > 0
        ? `${malformedCount} incomplete attendance record(s) were excluded because required fields were missing.`
        : null,
  };
}

/**
 * Normalizes `GET /api/AttendanceCorrection/GetMyAttendanceCorrectionRequests` responses.
 */
export function normalizeCorrectionRequestsPayload(rawJson: unknown): {
  requests: NormalizedCorrectionRequestItem[];
  totalCount: number;
  errorMessage: string | null;
} {
  if (!rawJson || typeof rawJson !== "object" || Array.isArray(rawJson)) {
    return { requests: [], totalCount: 0, errorMessage: "Unexpected correction requests response." };
  }
  const outer = rawJson as Record<string, unknown>;
  if (outer.success === false) {
    return {
      requests: [],
      totalCount: 0,
      errorMessage: toNullableString(outer.message) || "Failed to load correction requests.",
    };
  }

  const dataNode = outer.data ?? outer.Data;
  const rawList = Array.isArray(dataNode)
    ? dataNode
    : dataNode && typeof dataNode === "object" && Array.isArray((dataNode as Record<string, unknown>).items)
    ? ((dataNode as Record<string, unknown>).items as unknown[])
    : null;

  if (!rawList) {
    return { requests: [], totalCount: 0, errorMessage: "Correction requests response is missing items." };
  }

  const requests: NormalizedCorrectionRequestItem[] = [];
  for (const item of rawList) {
    if (!item || typeof item !== "object" || Array.isArray(item)) continue;
    const req = item as Record<string, unknown>;
    const attendanceCorrectionID = toSafeNumber(
      req.attendanceCorrectionID ?? req.AttendanceCorrectionID,
      0
    );
    if (attendanceCorrectionID <= 0) continue;

    const isFinalized = toSafeBool(
      req.isPayrollLocked ?? req.IsPayrollLocked ?? req.attendanceRecordIsFinalized ?? req.AttendanceRecordIsFinalized,
      false
    );

    requests.push({
      attendanceCorrectionID,
      correctionRequestNumber: String(
        req.correctionRequestNumber ?? req.CorrectionRequestNumber ?? `#${attendanceCorrectionID}`
      ),
      attendanceRecordID: toSafeNumber(req.attendanceRecordID ?? req.AttendanceRecordID, 0),
      employeeID: toSafeNumber(req.employeeID ?? req.EmployeeID, 0),
      employeeNumber: String(req.employeeNumber ?? req.EmployeeNumber ?? ""),
      employeeName: String(req.employeeName ?? req.EmployeeName ?? ""),
      departmentName: toNullableString(req.departmentName ?? req.DepartmentName),
      attendanceDate: toNullableString(req.attendanceDate ?? req.AttendanceDate) || "",
      shiftCode: toNullableString(req.shiftCode ?? req.ShiftCode),
      shiftName: toNullableString(req.shiftName ?? req.ShiftName),
      shiftStartTime: toNullableString(req.shiftStartTime ?? req.ShiftStartTime),
      shiftEndTime: toNullableString(req.shiftEndTime ?? req.ShiftEndTime),
      correctionType: String(req.correctionType ?? req.CorrectionType ?? ""),
      originalCheckIn: toNullableString(req.originalCheckIn ?? req.OriginalCheckIn),
      originalCheckOut: toNullableString(req.originalCheckOut ?? req.OriginalCheckOut),
      originalAttendanceStatus: toNullableString(
        req.originalAttendanceStatus ?? req.OriginalAttendanceStatus
      ),
      requestedCheckIn: toNullableString(req.requestedCheckIn ?? req.RequestedCheckIn),
      requestedCheckOut: toNullableString(req.requestedCheckOut ?? req.RequestedCheckOut),
      requestedAttendanceStatus: toNullableString(
        req.requestedAttendanceStatus ?? req.RequestedAttendanceStatus
      ),
      reasonCode: String(req.reasonCode ?? req.ReasonCode ?? ""),
      employeeReason: String(req.employeeReason ?? req.EmployeeReason ?? req.reason ?? req.Reason ?? ""),
      currentApprovalLevel: String(req.currentApprovalLevel ?? req.CurrentApprovalLevel ?? ""),
      correctionStatus: String(
        req.correctionStatus ?? req.CorrectionStatus ?? req.requestStatus ?? req.RequestStatus ?? "PENDING"
      ),
      managerEmployeeName: toNullableString(
        req.managerEmployeeName ?? req.ManagerEmployeeName ?? req.managerName ?? req.ManagerName
      ),
      managerDecision: toNullableString(req.managerDecision ?? req.ManagerDecision),
      managerDecisionDate: toNullableString(req.managerDecisionDate ?? req.ManagerDecisionDate),
      managerComments: toNullableString(req.managerComments ?? req.ManagerComments),
      hrEmployeeName: toNullableString(
        req.hrEmployeeName ?? req.HRApproverName ?? req.hrApproverName ?? req.HREmployeeName
      ),
      hrDecision: toNullableString(req.hrDecision ?? req.HRDecision),
      hrDecisionDate: toNullableString(req.hrDecisionDate ?? req.HRDecisionDate),
      hrComments: toNullableString(req.hrComments ?? req.HRComments),
      appliedDate: toNullableString(req.appliedDate ?? req.AppliedDate),
      rejectionReason: toNullableString(req.rejectionReason ?? req.RejectionReason),
      returnReason: toNullableString(req.returnReason ?? req.ReturnReason ?? req.cancellationReason ?? req.CancellationReason),
      isPayrollLocked: isFinalized,
      createdDate: String(
        req.createdDate ?? req.CreatedDate ?? req.requestedDate ?? req.RequestedDate ?? ""
      ),
    });
  }

  const totalCount =
    dataNode && typeof dataNode === "object" && !Array.isArray(dataNode)
      ? toSafeNumber((dataNode as Record<string, unknown>).totalCount, requests.length)
      : requests.length;

  return { requests, totalCount, errorMessage: null };
}

export interface NormalizedApprovalQueueItem {
  attendanceCorrectionID: number;
  correctionRequestNumber: string;
  attendanceRecordID: number;
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  departmentName: string | null;
  attendanceDate: string;
  shiftCode: string | null;
  shiftName: string | null;
  correctionType: string;
  originalCheckIn: string | null;
  originalCheckOut: string | null;
  requestedCheckIn: string | null;
  requestedCheckOut: string | null;
  reasonCode: string;
  employeeReason: string;
  currentApprovalLevel: string;
  correctionStatus: string;
  managerEmployeeName: string | null;
  managerDecisionDate: string | null;
  managerDecision: string | null;
  hrEmployeeName: string | null;
  hrDecisionDate: string | null;
  hrDecision: string | null;
  isFinalApproval: boolean;
  isPayrollLocked: boolean;
  createdDate: string;
}

export interface NormalizedBiometricPunchLog {
  logID: number;
  punchTime: string;
  punchDirection: string;
  deviceName: string;
  verificationMethod: string;
}

export interface NormalizedApprovalHistoryEntry {
  approvalID: number;
  approvalLevel: string;
  approverName: string;
  decision: string;
  comments: string;
  createdDate: string;
}

export interface NormalizedApprovalDetailsData {
  correction: NormalizedApprovalQueueItem;
  biometricPunches: NormalizedBiometricPunchLog[];
  approvalHistory: NormalizedApprovalHistoryEntry[];
}

export interface ApprovalQueueNormalizationResult {
  items: NormalizedApprovalQueueItem[];
  totalCount: number;
  malformedCount: number;
  errorMessage: string | null;
}

function normalizeSingleApprovalItem(raw: Record<string, unknown>): NormalizedApprovalQueueItem | null {
  const attendanceCorrectionID = toSafeNumber(
    raw.attendanceCorrectionID ?? raw.AttendanceCorrectionID,
    0
  );
  const correctionRequestNumber = toNullableString(
    raw.correctionRequestNumber ?? raw.CorrectionRequestNumber
  );
  const employeeName = toNullableString(raw.employeeName ?? raw.EmployeeName);
  const attendanceDate = toNullableString(raw.attendanceDate ?? raw.AttendanceDate);

  if (attendanceCorrectionID <= 0 || !correctionRequestNumber || !employeeName || !attendanceDate) {
    return null;
  }

  return {
    attendanceCorrectionID,
    correctionRequestNumber,
    attendanceRecordID: toSafeNumber(raw.attendanceRecordID ?? raw.AttendanceRecordID, 0),
    employeeID: toSafeNumber(raw.employeeID ?? raw.EmployeeID, 0),
    employeeNumber: String(raw.employeeNumber ?? raw.EmployeeNumber ?? ""),
    employeeName,
    departmentName: toNullableString(raw.departmentName ?? raw.DepartmentName),
    attendanceDate,
    shiftCode: toNullableString(raw.shiftCode ?? raw.ShiftCode),
    shiftName: toNullableString(raw.shiftName ?? raw.ShiftName),
    correctionType: String(raw.correctionType ?? raw.CorrectionType ?? ""),
    originalCheckIn: toNullableString(raw.originalCheckIn ?? raw.OriginalCheckIn),
    originalCheckOut: toNullableString(raw.originalCheckOut ?? raw.OriginalCheckOut),
    requestedCheckIn: toNullableString(raw.requestedCheckIn ?? raw.RequestedCheckIn),
    requestedCheckOut: toNullableString(raw.requestedCheckOut ?? raw.RequestedCheckOut),
    reasonCode: String(raw.reasonCode ?? raw.ReasonCode ?? ""),
    employeeReason: String(raw.employeeReason ?? raw.EmployeeReason ?? raw.reason ?? raw.Reason ?? ""),
    currentApprovalLevel: String(raw.currentApprovalLevel ?? raw.CurrentApprovalLevel ?? ""),
    correctionStatus: String(
      raw.correctionStatus ?? raw.CorrectionStatus ?? raw.requestStatus ?? raw.RequestStatus ?? "UNKNOWN"
    ),
    managerEmployeeName: toNullableString(
      raw.managerEmployeeName ?? raw.ManagerEmployeeName ?? raw.managerName ?? raw.ManagerName
    ),
    managerDecisionDate: toNullableString(raw.managerDecisionDate ?? raw.ManagerDecisionDate),
    managerDecision: toNullableString(raw.managerDecision ?? raw.ManagerDecision),
    hrEmployeeName: toNullableString(
      raw.hrEmployeeName ?? raw.HRApproverName ?? raw.hrApproverName ?? raw.HREmployeeName
    ),
    hrDecisionDate: toNullableString(raw.hrDecisionDate ?? raw.HRDecisionDate),
    hrDecision: toNullableString(raw.hrDecision ?? raw.HRDecision),
    isFinalApproval: toSafeBool(raw.isFinalApproval ?? raw.IsFinalApproval, false),
    isPayrollLocked: toSafeBool(
      raw.isPayrollLocked ?? raw.IsPayrollLocked ?? raw.isFinalized ?? raw.IsFinalized,
      false
    ),
    createdDate: String(
      raw.createdDate ?? raw.CreatedDate ?? raw.requestedDate ?? raw.RequestedDate ?? ""
    ),
  };
}

/**
 * Normalizes and validates `GET /api/AttendanceCorrection/GetAttendanceCorrectionApprovalQueue`.
 * Excludes malformed rows missing required identity/date fields instead of rendering placeholders.
 */
export function normalizeApprovalQueuePayload(rawJson: unknown): ApprovalQueueNormalizationResult {
  if (!rawJson || typeof rawJson !== "object" || Array.isArray(rawJson)) {
    return {
      items: [],
      totalCount: 0,
      malformedCount: 0,
      errorMessage: "Approval queue returned an unexpected response format.",
    };
  }

  const outer = rawJson as Record<string, unknown>;
  if (outer.success === false) {
    return {
      items: [],
      totalCount: 0,
      malformedCount: 0,
      errorMessage: toNullableString(outer.message) || "Failed to load approval queue.",
    };
  }

  const dataNode = outer.data ?? outer.Data;
  const rawList = Array.isArray(dataNode)
    ? dataNode
    : dataNode && typeof dataNode === "object" && Array.isArray((dataNode as Record<string, unknown>).items)
    ? ((dataNode as Record<string, unknown>).items as unknown[])
    : null;

  if (!rawList) {
    return {
      items: [],
      totalCount: 0,
      malformedCount: 0,
      errorMessage: "Approval queue response is missing the queue list.",
    };
  }

  const items: NormalizedApprovalQueueItem[] = [];
  let malformedCount = 0;

  for (const raw of rawList) {
    if (!raw || typeof raw !== "object" || Array.isArray(raw)) {
      malformedCount++;
      continue;
    }
    const normalized = normalizeSingleApprovalItem(raw as Record<string, unknown>);
    if (!normalized) {
      malformedCount++;
      continue;
    }
    items.push(normalized);
  }

  if (rawList.length > 0 && items.length === 0) {
    return {
      items: [],
      totalCount: 0,
      malformedCount,
      errorMessage: `Received ${rawList.length} incomplete approval queue record(s) without valid request numbers, employees, or dates.`,
    };
  }

  const totalCount =
    dataNode && typeof dataNode === "object" && !Array.isArray(dataNode)
      ? toSafeNumber((dataNode as Record<string, unknown>).totalCount, items.length)
      : items.length;

  return {
    items,
    totalCount,
    malformedCount,
    errorMessage:
      malformedCount > 0
        ? `${malformedCount} incomplete approval queue record(s) were excluded because required fields were missing.`
        : null,
  };
}

/**
 * Normalizes `GET /api/AttendanceCorrection/GetAttendanceCorrectionApprovalDetails`.
 */
export function normalizeApprovalDetailsPayload(
  rawJson: unknown,
  fallbackItem: NormalizedApprovalQueueItem
): NormalizedApprovalDetailsData | null {
  if (!rawJson || typeof rawJson !== "object" || Array.isArray(rawJson)) return null;
  const outer = rawJson as Record<string, unknown>;
  if (outer.success === false) return null;

  const d = (outer.data ?? outer.Data ?? outer) as Record<string, unknown>;
  const rawDetails = (d.details ?? d.correction ?? d.Details ?? d.Correction) as
    | Record<string, unknown>
    | undefined;
  const correction =
    rawDetails && typeof rawDetails === "object" && !Array.isArray(rawDetails)
      ? normalizeSingleApprovalItem(rawDetails) ?? fallbackItem
      : fallbackItem;

  const rawPunches = Array.isArray(d.punches ?? d.biometricPunches)
    ? ((d.punches ?? d.biometricPunches) as unknown[])
    : [];
  const biometricPunches: NormalizedBiometricPunchLog[] = rawPunches
    .filter((p): p is Record<string, unknown> => Boolean(p && typeof p === "object" && !Array.isArray(p)))
    .map((p, idx) => ({
      logID: toSafeNumber(p.logID ?? p.LogID ?? p.biometricLogID ?? p.BiometricLogID, idx + 1),
      punchTime: String(p.punchTime ?? p.PunchTime ?? ""),
      punchDirection: String(p.punchDirection ?? p.PunchDirection ?? p.punchType ?? p.PunchType ?? "PUNCH"),
      deviceName: String(p.deviceName ?? p.DeviceName ?? p.deviceID ?? p.DeviceID ?? "—"),
      verificationMethod: String(
        p.verificationMethod ?? p.VerificationMethod ?? p.sourceRecordID ?? p.SourceRecordID ?? "Biometric"
      ),
    }));

  const rawHistory = Array.isArray(d.history ?? d.approvalHistory)
    ? ((d.history ?? d.approvalHistory) as unknown[])
    : [];
  const approvalHistory: NormalizedApprovalHistoryEntry[] = rawHistory
    .filter((h): h is Record<string, unknown> => Boolean(h && typeof h === "object" && !Array.isArray(h)))
    .map((h, idx) => ({
      approvalID: toSafeNumber(h.approvalID ?? h.ApprovalID, idx + 1),
      approvalLevel: String(
        h.approvalLevelName ?? h.ApprovalLevelName ?? h.approvalLevel ?? h.ApprovalLevel ?? ""
      ),
      approverName: String(h.approverName ?? h.ApproverName ?? "Approver"),
      decision: String(h.decision ?? h.Decision ?? ""),
      comments: String(h.comments ?? h.Comments ?? ""),
      createdDate: String(h.createdDate ?? h.CreatedDate ?? h.decisionDate ?? h.DecisionDate ?? ""),
    }));

  return {
    correction,
    biometricPunches,
    approvalHistory,
  };
}

export interface ApprovalStageDecisionInfo {
  stage: "PENDING_MANAGER" | "PENDING_HR" | "COMPLETED" | "RETURNED" | "OTHER";
  canDecide: boolean;
  targetEndpoint: "DecideAttendanceCorrectionManager" | "DecideAttendanceCorrectionHR" | null;
  readOnlyReason: string | null;
}

/**
 * Determines whether the signed-in approver can act on a correction request based on its true status & permissions.
 * Prevents duplicate decisions on completed (APPROVED/APPLIED/REJECTED/CANCELLED) requests
 * and prevents routing non-manager requests to DecideAttendanceCorrectionManager.
 */
export function getApprovalStageDecisionInfo(
  item: NormalizedApprovalQueueItem,
  permissions: { hasManagerAccess: boolean; hasHRAccess: boolean }
): ApprovalStageDecisionInfo {
  const status = (item.correctionStatus || "").trim().toUpperCase();

  if (["APPROVED", "APPLIED", "REJECTED", "CANCELLED"].includes(status)) {
    return {
      stage: "COMPLETED",
      canDecide: false,
      targetEndpoint: null,
      readOnlyReason: `This request is already ${status.toLowerCase()} and finalized. No further approval actions are available.`,
    };
  }

  if (status === "RETURNED") {
    return {
      stage: "RETURNED",
      canDecide: false,
      targetEndpoint: null,
      readOnlyReason: "This request was returned to the employee for clarification and is awaiting resubmission.",
    };
  }

  if (item.isPayrollLocked) {
    return {
      stage: status === "PENDING_HR" ? "PENDING_HR" : status === "PENDING_MANAGER" ? "PENDING_MANAGER" : "OTHER",
      canDecide: false,
      targetEndpoint: null,
      readOnlyReason: "This attendance record is locked for payroll and cannot be modified.",
    };
  }

  if (status === "PENDING_MANAGER" || status === "PENDING_HR") {
    if (!permissions.hasHRAccess) {
      return {
        stage: "PENDING_HR",
        canDecide: false,
        targetEndpoint: null,
        readOnlyReason: "Awaiting HR review. You do not have HR Correction Approvals permission (AccessID 6006).",
      };
    }
    return {
      stage: "PENDING_HR",
      canDecide: true,
      targetEndpoint: "DecideAttendanceCorrectionHR",
      readOnlyReason: null,
    };
  }

  return {
    stage: "OTHER",
    canDecide: false,
    targetEndpoint: null,
    readOnlyReason: `Request status "${status || "UNKNOWN"}" cannot be acted on from this dialog.`,
  };
}
