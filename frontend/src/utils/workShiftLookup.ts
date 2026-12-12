// utils/workShiftLookup.ts
// Normalizes GetActiveWorkShiftLookup responses, classifies lookup states,
// formats shift options with working days & times, and validates assignment dates against payroll periods.

export type ShiftLookupStatus = "loading" | "ready" | "empty" | "forbidden" | "error";

export interface NormalizedWorkShiftOption {
  shiftID: number;
  shiftCode: string;
  shiftName: string;
  startTimeFormatted: string;
  endTimeFormatted: string;
  isOvernightShift: boolean;
  workingDaysSummary: string | null;
  breakDurationMinutes: number;
  lateGraceMinutes: number;
  isActive: boolean;
}

export interface ShiftLookupFetchResult {
  status: ShiftLookupStatus;
  shifts: NormalizedWorkShiftOption[];
  errorMessage: string | null;
}

export interface PayrollPeriodSummaryOption {
  payrollPeriodID: number;
  periodCode: string;
  periodName: string;
  startDate: string; // YYYY-MM-DD
  endDate: string;   // YYYY-MM-DD
  status: string;
}

export interface AssignmentPeriodCoverageCheck {
  severity: "info" | "warning";
  coversFullPeriod: boolean;
  uncoveredBeforeStartDays: boolean;
  outsidePeriod: boolean;
  message: string;
  suggestedStartDate?: string;
}

function toSafeNumber(val: unknown, fallback = 0): number {
  if (val === null || val === undefined || val === "") return fallback;
  const n = Number(val);
  return Number.isFinite(n) ? n : fallback;
}

function toSafeBool(val: unknown, fallback = false): boolean {
  if (val === null || val === undefined) return fallback;
  if (typeof val === "boolean") return val;
  if (typeof val === "number") return val !== 0;
  if (typeof val === "string") return val.toLowerCase() === "true" || val === "1";
  return Boolean(val);
}

/**
 * Normalizes the response of `GET /api/WorkShift/GetActiveWorkShiftLookup` into active shift items.
 * Returns `null` when the payload is malformed / indicates `success === false`.
 */
export function normalizeWorkShiftLookupPayload(rawJson: unknown): NormalizedWorkShiftOption[] | null {
  if (!rawJson) return null;

  let list: unknown[] | null = null;
  if (Array.isArray(rawJson)) {
    list = rawJson;
  } else if (typeof rawJson === "object") {
    const obj = rawJson as Record<string, unknown>;
    if (obj.success === false) return null;
    if (Array.isArray(obj.data)) {
      list = obj.data;
    } else if (Array.isArray(obj.Data)) {
      list = obj.Data;
    }
  }

  if (!list) return null;

  const normalized: NormalizedWorkShiftOption[] = [];
  for (const raw of list) {
    if (!raw || typeof raw !== "object" || Array.isArray(raw)) continue;
    const s = raw as Record<string, unknown>;
    const shiftID = toSafeNumber(s.shiftID ?? s.ShiftID ?? s.shiftId ?? s.value, 0);
    const isActive = toSafeBool(s.isActive ?? s.IsActive, true);
    if (shiftID <= 0 || !isActive) continue;

    normalized.push({
      shiftID,
      shiftCode: String(s.shiftCode ?? s.ShiftCode ?? "").trim(),
      shiftName: String(s.shiftName ?? s.ShiftName ?? "").trim(),
      startTimeFormatted: String(s.startTimeFormatted ?? s.StartTimeFormatted ?? "").trim(),
      endTimeFormatted: String(s.endTimeFormatted ?? s.EndTimeFormatted ?? "").trim(),
      isOvernightShift: toSafeBool(s.isOvernightShift ?? s.IsOvernightShift, false),
      workingDaysSummary: (s.workingDaysSummary ?? s.WorkingDaysSummary ?? null) as string | null,
      breakDurationMinutes: toSafeNumber(s.breakDurationMinutes ?? s.BreakDurationMinutes, 0),
      lateGraceMinutes: toSafeNumber(s.lateGraceMinutes ?? s.LateGraceMinutes, 0),
      isActive: true,
    });
  }

  return normalized;
}

/**
 * Classifies HTTP status + parsed JSON from `GetActiveWorkShiftLookup`.
 */
export function classifyShiftLookupResponse(
  httpStatus: number,
  ok: boolean,
  rawJson: unknown
): ShiftLookupFetchResult {
  if (httpStatus === 403) {
    const msg =
      rawJson && typeof rawJson === "object" && "message" in rawJson && typeof (rawJson as Record<string, unknown>).message === "string"
        ? String((rawJson as Record<string, unknown>).message)
        : "Access denied. You do not have Work Shift or Shift Assignment permission to load active shifts.";
    return { status: "forbidden", shifts: [], errorMessage: msg };
  }

  if (!ok) {
    const msg =
      rawJson && typeof rawJson === "object" && "message" in rawJson && typeof (rawJson as Record<string, unknown>).message === "string"
        ? String((rawJson as Record<string, unknown>).message)
        : `Failed to load active work shifts (HTTP ${httpStatus}).`;
    return { status: "error", shifts: [], errorMessage: msg };
  }

  const shifts = normalizeWorkShiftLookupPayload(rawJson);
  if (shifts === null) {
    return {
      status: "error",
      shifts: [],
      errorMessage: "Work shift lookup returned an unexpected response format.",
    };
  }

  if (shifts.length === 0) {
    return { status: "empty", shifts: [], errorMessage: null };
  }

  return { status: "ready", shifts, errorMessage: null };
}

/**
 * Formats a work shift option for display in SmartSelect/StandardSelect.
 */
export function formatWorkShiftSelectOption(s: NormalizedWorkShiftOption) {
  const timePart =
    s.startTimeFormatted && s.endTimeFormatted
      ? `${s.startTimeFormatted} - ${s.endTimeFormatted}${s.isOvernightShift ? " (Overnight)" : ""}`
      : s.isOvernightShift
      ? "Overnight"
      : "";
  const daysPart = s.workingDaysSummary ? s.workingDaysSummary : "";
  const description = [timePart, daysPart].filter(Boolean).join(" · ");

  return {
    value: String(s.shiftID),
    label: s.shiftCode && s.shiftName ? `${s.shiftCode} - ${s.shiftName}` : s.shiftName || s.shiftCode || `Shift #${s.shiftID}`,
    description: description || undefined,
    keywords: [s.shiftCode, s.shiftName, s.workingDaysSummary || ""].filter(Boolean),
  };
}

/**
 * Evaluates whether a shift assignment's effective date range covers the target payroll period.
 */
export function checkAssignmentAgainstPayrollPeriod(
  effectiveFrom: string,
  effectiveTo: string,
  isOngoing: boolean,
  period: PayrollPeriodSummaryOption | null
): AssignmentPeriodCoverageCheck | null {
  if (!period || !effectiveFrom) return null;

  const pStart = period.startDate.slice(0, 10);
  const pEnd = period.endDate.slice(0, 10);
  if (!pStart || !pEnd) return null;

  if (effectiveFrom > pEnd || (!isOngoing && effectiveTo && effectiveTo < pStart)) {
    return {
      severity: "warning",
      coversFullPeriod: false,
      uncoveredBeforeStartDays: effectiveFrom > pStart,
      outsidePeriod: true,
      message: `These dates (${effectiveFrom}${isOngoing ? " onward" : ` to ${effectiveTo}`}) do not overlap ${period.periodName} (${pStart} to ${pEnd}).`,
      suggestedStartDate: pStart,
    };
  }

  if (effectiveFrom > pStart) {
    return {
      severity: "warning",
      coversFullPeriod: false,
      uncoveredBeforeStartDays: true,
      outsidePeriod: false,
      message: `An assignment starting ${effectiveFrom} will not cover earlier scheduled days (${pStart} onward) in ${period.periodName} (${pStart} to ${pEnd}). If the employee worked from the start of the period and has no conflicting shift, set Effective From to ${pStart}.`,
      suggestedStartDate: pStart,
    };
  }

  if (!isOngoing && effectiveTo && effectiveTo < pEnd) {
    return {
      severity: "warning",
      coversFullPeriod: false,
      uncoveredBeforeStartDays: false,
      outsidePeriod: false,
      message: `This assignment ends on ${effectiveTo}, leaving days after ${effectiveTo} up to ${pEnd} uncovered in ${period.periodName}.`,
    };
  }

  return {
    severity: "info",
    coversFullPeriod: true,
    uncoveredBeforeStartDays: false,
    outsidePeriod: false,
    message: `Covers the full ${period.periodName} period (${pStart} to ${pEnd}).`,
  };
}
