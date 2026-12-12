// utils/sriLankanNic.ts
// Parses old (9 digits + V/X) and new (12 digits) Sri Lankan NIC numbers
// to derive Date of Birth (YYYY-MM-DD) and Gender ("Male" | "Female").

export type NicGender = "Male" | "Female";

export interface ParsedSriLankanNic {
  valid: boolean;
  format?: "OLD" | "NEW";
  normalizedNic: string;
  dateOfBirth?: string; // YYYY-MM-DD
  gender?: NicGender;
  birthYear?: number;
  error?: string;
}

// Sri Lankan Department of Registration of Persons always encodes day-of-year
// against a 366-day leap-year calendar (Feb = 29 days, so Mar 1 is always day 61).
const NIC_MONTH_DAYS = [31, 29, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31] as const;

function isLeapYear(year: number): boolean {
  return (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0;
}

function pad2(n: number): string {
  return String(n).padStart(2, "0");
}

/**
 * Parses a Sri Lankan NIC string (old 9-digit + V/X or new 12-digit).
 * Returns derived `dateOfBirth` (YYYY-MM-DD) and `gender` ("Male" | "Female") when valid.
 */
export function parseSriLankanNic(rawInput: string | null | undefined): ParsedSriLankanNic {
  const normalized = (rawInput ?? "").trim().toUpperCase();
  if (!normalized) {
    return { valid: false, normalizedNic: "" };
  }

  let birthYear: number;
  let rawDay: number;
  let format: "OLD" | "NEW";

  if (/^\d{9}[VX]$/.test(normalized)) {
    format = "OLD";
    birthYear = 1900 + parseInt(normalized.slice(0, 2), 10);
    rawDay = parseInt(normalized.slice(2, 5), 10);
  } else if (/^\d{12}$/.test(normalized)) {
    format = "NEW";
    birthYear = parseInt(normalized.slice(0, 4), 10);
    rawDay = parseInt(normalized.slice(4, 7), 10);
  } else {
    return {
      valid: false,
      normalizedNic: normalized,
      error: "Use 9 digits + V/X (e.g. 951234567V) or 12 digits (e.g. 199512345678).",
    };
  }

  if (birthYear < 1900 || birthYear > 2100) {
    return {
      valid: false,
      normalizedNic: normalized,
      error: "Birth year in NIC is out of valid range.",
    };
  }

  let gender: NicGender;
  let dayOfYear: number;

  if (rawDay >= 1 && rawDay <= 366) {
    gender = "Male";
    dayOfYear = rawDay;
  } else if (rawDay >= 501 && rawDay <= 866) {
    gender = "Female";
    dayOfYear = rawDay - 500;
  } else {
    return {
      valid: false,
      normalizedNic: normalized,
      error: "Invalid day-of-year digits in NIC.",
    };
  }

  let remaining = dayOfYear;
  let month = 1;
  for (let i = 0; i < NIC_MONTH_DAYS.length; i++) {
    if (remaining <= NIC_MONTH_DAYS[i]) {
      month = i + 1;
      break;
    }
    remaining -= NIC_MONTH_DAYS[i];
  }
  const day = remaining;

  if (month === 2 && day === 29 && !isLeapYear(birthYear)) {
    return {
      valid: false,
      normalizedNic: normalized,
      error: `${birthYear} is not a leap year (Feb 29 is invalid).`,
    };
  }

  return {
    valid: true,
    format,
    normalizedNic: normalized,
    dateOfBirth: `${birthYear}-${pad2(month)}-${pad2(day)}`,
    gender,
    birthYear,
  };
}
