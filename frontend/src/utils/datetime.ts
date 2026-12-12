// Provides centralized date-time formatting, parsing, and relative time calculation.
// Canonical Date-Time Policy: Server timestamps are in UTC. Client renders in local timezone.

import { useState, useEffect } from "react";

export const DEFAULT_APP_TIMEZONE = "Asia/Colombo";
export const DEFAULT_APP_TIMEZONE_LABEL = "IST";

const SHORT_MONTHS = [
  "Jan", "Feb", "Mar", "Apr", "May", "Jun",
  "Jul", "Aug", "Sep", "Oct", "Nov", "Dec",
] as const;

export function hasExplicitTimezone(value: string): boolean {
  return /(?:Z|[+-]\d{2}(?::?\d{2})?)$/i.test(value.trim());
}

function getTimezoneLabel(timeZone: string, date: Date): string {
  if (timeZone === "Asia/Colombo") return "IST";
  try {
    const parts = new Intl.DateTimeFormat("en-US", {
      timeZone,
      timeZoneName: "short",
    }).formatToParts(date);
    return parts.find((p) => p.type === "timeZoneName")?.value ?? timeZone;
  } catch {
    return timeZone;
  }
}

function extractPartsInTimeZone(
  date: Date,
  timeZone: string
): { year: number; month: number; day: number; hours: number; minutes: number; seconds: number } | null {
  try {
    const parts = new Intl.DateTimeFormat("en-US", {
      timeZone,
      year: "numeric",
      month: "numeric",
      day: "numeric",
      hour: "numeric",
      minute: "numeric",
      second: "numeric",
      hour12: false,
    }).formatToParts(date);
    const get = (type: string) => Number(parts.find((p) => p.type === type)?.value ?? NaN);
    const year = get("year");
    const month = get("month");
    const day = get("day");
    let hours = get("hour");
    if (hours === 24) hours = 0;
    const minutes = get("minute");
    const seconds = get("second");
    if ([year, month, day, hours, minutes, seconds].some((n) => Number.isNaN(n))) {
      return null;
    }
    return { year, month, day, hours, minutes, seconds };
  } catch {
    return null;
  }
}

function isValidCalendarDate(year: number, month: number, day: number): boolean {
  if (month < 1 || month > 12 || day < 1 || day > 31) return false;
  const d = new Date(Date.UTC(year, month - 1, day));
  return d.getUTCFullYear() === year && d.getUTCMonth() === month - 1 && d.getUTCDate() === day;
}

export interface DisplayDateTimeOptions {
  /** Include seconds in time (default: true -> "10 Dec 2026, 8:23:34 AM"). */
  includeSeconds?: boolean;
  /** Append timezone abbreviation when source timestamp had an explicit timezone (default: false). */
  includeTimezoneLabel?: boolean;
  /** Target IANA timezone for explicit-offset timestamps (default: "Asia/Colombo"). */
  timeZone?: string;
  /** Fallback string when input is null/empty/invalid (default: "—"). */
  fallback?: string;
}

interface ParsedDisplayParts {
  year: number;
  month: number;
  day: number;
  hours: number;
  minutes: number;
  seconds: number;
  hasTime: boolean;
  timezoneLabel: string | null;
}

function parseDisplayParts(input: unknown, timeZone: string): ParsedDisplayParts | null {
  if (input === null || input === undefined || input === "") return null;

  if (input instanceof Date || typeof input === "number") {
    const d = input instanceof Date ? input : new Date(input);
    if (Number.isNaN(d.getTime())) return null;
    const p = extractPartsInTimeZone(d, timeZone);
    if (!p) return null;
    return { ...p, hasTime: true, timezoneLabel: getTimezoneLabel(timeZone, d) };
  }

  if (typeof input !== "string") return null;
  const trimmed = input.trim();
  if (!trimmed) return null;

  // Date-only ISO or midnight SQL date (e.g. "2026-12-10" or "2026-12-10T00:00:00" without offset)
  const dateOnlyMatch = trimmed.match(/^(\d{4})-(\d{2})-(\d{2})$/);
  if (dateOnlyMatch) {
    const year = parseInt(dateOnlyMatch[1], 10);
    const month = parseInt(dateOnlyMatch[2], 10);
    const day = parseInt(dateOnlyMatch[3], 10);
    if (!isValidCalendarDate(year, month, day)) return null;
    return { year, month, day, hours: 0, minutes: 0, seconds: 0, hasTime: false, timezoneLabel: null };
  }

  // Explicit timezone offset / Z -> convert exact instant to configured application timezone
  if (hasExplicitTimezone(trimmed)) {
    const normalized = /^\d{4}-\d{2}-\d{2} \d{2}:\d{2}/.test(trimmed)
      ? trimmed.replace(" ", "T")
      : trimmed;
    const d = new Date(normalized);
    if (Number.isNaN(d.getTime())) return null;
    const p = extractPartsInTimeZone(d, timeZone);
    if (!p) return null;
    return { ...p, hasTime: true, timezoneLabel: getTimezoneLabel(timeZone, d) };
  }

  // Timezone-free SQL/ISO timestamp (e.g. "2026-12-10T08:23:34.9155100" or "2026-12-10 08:23:34")
  // Do NOT guess UTC: preserve its exact calendar date & wall-clock time.
  const isoLocalMatch = trimmed.match(
    /^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2})(?:\.\d+)?)?)?$/
  );
  if (isoLocalMatch) {
    const year = parseInt(isoLocalMatch[1], 10);
    const month = parseInt(isoLocalMatch[2], 10);
    const day = parseInt(isoLocalMatch[3], 10);
    if (!isValidCalendarDate(year, month, day)) return null;
    const hours = isoLocalMatch[4] !== undefined ? parseInt(isoLocalMatch[4], 10) : 0;
    const minutes = isoLocalMatch[5] !== undefined ? parseInt(isoLocalMatch[5], 10) : 0;
    const seconds = isoLocalMatch[6] !== undefined ? parseInt(isoLocalMatch[6], 10) : 0;
    if (hours > 23 || minutes > 59 || seconds > 59) return null;
    return {
      year,
      month,
      day,
      hours,
      minutes,
      seconds,
      hasTime: isoLocalMatch[4] !== undefined,
      timezoneLabel: null,
    };
  }

  // Fallback for other date strings (RFC 2822, etc.)
  const parsed = new Date(trimmed);
  if (Number.isNaN(parsed.getTime())) return null;
  const p = extractPartsInTimeZone(parsed, timeZone);
  if (!p) return null;
  return { ...p, hasTime: true, timezoneLabel: getTimezoneLabel(timeZone, parsed) };
}

/**
 * Formats a date-only value or timestamp's calendar date as "10 Dec 2026".
 * Date-only inputs ("2026-12-10") never shift across timezones.
 */
export function formatDisplayDate(
  dateInput: unknown,
  fallback: string = "—",
  timeZone: string = DEFAULT_APP_TIMEZONE
): string {
  const p = parseDisplayParts(dateInput, timeZone);
  if (!p) return fallback;
  const monthStr = SHORT_MONTHS[p.month - 1] ?? String(p.month);
  return `${p.day} ${monthStr} ${p.year}`;
}

/**
 * Formats a date-time value as "10 Dec 2026, 8:23:34 AM" (or without seconds if includeSeconds: false).
 * - Explicit-timezone inputs (Z / +HH:mm) are converted to `timeZone` (default: Asia/Colombo).
 * - Timezone-free SQL values are formatted directly without guessing UTC.
 */
export function formatDisplayDateTime(
  dateInput: unknown,
  options: DisplayDateTimeOptions = {}
): string {
  const fallback = options.fallback ?? "—";
  const timeZone = options.timeZone ?? DEFAULT_APP_TIMEZONE;
  const includeSeconds = options.includeSeconds !== false;

  const p = parseDisplayParts(dateInput, timeZone);
  if (!p) return fallback;

  const monthStr = SHORT_MONTHS[p.month - 1] ?? String(p.month);
  const period = p.hours >= 12 ? "PM" : "AM";
  const displayHour = p.hours % 12 === 0 ? 12 : p.hours % 12;
  const padMin = String(p.minutes).padStart(2, "0");
  const padSec = String(p.seconds).padStart(2, "0");
  const timeStr = includeSeconds
    ? `${displayHour}:${padMin}:${padSec} ${period}`
    : `${displayHour}:${padMin} ${period}`;

  const tzSuffix = options.includeTimezoneLabel && p.timezoneLabel ? ` ${p.timezoneLabel}` : "";
  return `${p.day} ${monthStr} ${p.year}, ${timeStr}${tzSuffix}`;
}

/**
 * Formats only the time portion as "8:23:34 AM" (or "8:23 AM" if includeSeconds: false).
 */
export function formatDisplayTime(
  dateInput: unknown,
  options: { includeSeconds?: boolean; timeZone?: string; fallback?: string } = {}
): string {
  const fallback = options.fallback ?? "—";
  const timeZone = options.timeZone ?? DEFAULT_APP_TIMEZONE;
  const includeSeconds = options.includeSeconds !== false;

  const p = parseDisplayParts(dateInput, timeZone);
  if (!p) return fallback;

  const period = p.hours >= 12 ? "PM" : "AM";
  const displayHour = p.hours % 12 === 0 ? 12 : p.hours % 12;
  const padMin = String(p.minutes).padStart(2, "0");
  const padSec = String(p.seconds).padStart(2, "0");
  return includeSeconds
    ? `${displayHour}:${padMin}:${padSec} ${period}`
    : `${displayHour}:${padMin} ${period}`;
}

/**
 * Parses any date input into a valid JavaScript Date object in UTC.
 * Follows the canonical policy:
 * 1. Accepts standard ISO 8601 UTC strings with 'Z' (e.g. "2026-11-18T05:52:47.380Z").
 * 2. Accepts ISO strings with explicit timezone offsets (e.g. "+00:00", "+05:30").
 * 3. Legacy compatibility: If a server date-time string lacks an offset/Z, it is safely
 *    interpreted as UTC (since the system database stores system timestamps in UTC).
 * 4. Rejects or safely handles invalid dates, undefined, null, and non-date strings without throwing.
 */
export function parseUtcTimestamp(dateInput: unknown): Date | null {
  if (dateInput === null || dateInput === undefined || dateInput === "") {
    return null;
  }

  if (dateInput instanceof Date) {
    return isNaN(dateInput.getTime()) ? null : dateInput;
  }

  if (typeof dateInput === "number") {
    const d = new Date(dateInput);
    return isNaN(d.getTime()) ? null : d;
  }

  if (typeof dateInput !== "string") {
    return null;
  }

  let str = dateInput.trim();
  if (!str) return null;

  // If format is like "2026-11-18 05:52:47", normalize space to T
  if (/^\d{4}-\d{2}-\d{2} \d{2}:\d{2}/.test(str)) {
    str = str.replace(" ", "T");
  }

  // Legacy compatibility rule:
  // If string contains date and time ("YYYY-MM-DDTHH:mm...") without trailing 'Z' or timezone offset (+/-HH:mm),
  // append 'Z' because the system stores all event timestamps in UTC.
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(str)) {
    const hasTimezone = /Z|[+-]\d{2}(?::?\d{2})?$/i.test(str);
    if (!hasTimezone) {
      str = str + "Z";
    }
  }

  const parsed = new Date(str);
  return isNaN(parsed.getTime()) ? null : parsed;
}

export interface RelativeTimeOptions {
  now?: Date;
  verbose?: boolean;
}

/**
 * Calculates user-friendly relative time label from a UTC timestamp.
 * - Safely handles invalid/null inputs -> returns "—" (never "Invalid Date").
 * - Future timestamps (e.g. due to minor server/client clock drift) safely return "Just now" (never negative).
 * - Relative labels:
 *   - "Just now" (< 60s)
 *   - "Xm ago" or "X minutes ago" (< 60m)
 *   - "Xh ago" or "X hours ago" (< 24h)
 *   - "Yesterday" (calendar day difference === 1)
 *   - "Xd ago" or "X days ago" (< 7d)
 *   - Formatted local short date (>= 7d, e.g. "Nov 18")
 */
export function formatRelativeTime(
  dateInput: unknown,
  options: RelativeTimeOptions = {}
): string {
  const date = parseUtcTimestamp(dateInput);
  if (!date) return "—";

  const now = options.now ?? new Date();
  const diffMs = now.getTime() - date.getTime();

  // If timestamp is slightly in the future due to minor clock skew, treat as Just now
  if (diffMs < 0) {
    return "Just now";
  }

  const diffSec = Math.floor(diffMs / 1000);
  const diffMin = Math.floor(diffSec / 60);
  const diffHours = Math.floor(diffMin / 60);
  const diffDays = Math.floor(diffHours / 24);

  if (diffSec < 60) {
    return "Just now";
  }

  if (diffMin < 60) {
    if (options.verbose) {
      return diffMin === 1 ? "1 minute ago" : `${diffMin} minutes ago`;
    }
    return `${diffMin}m ago`;
  }

  if (diffHours < 24) {
    if (options.verbose) {
      return diffHours === 1 ? "1 hour ago" : `${diffHours} hours ago`;
    }
    return `${diffHours}h ago`;
  }

  if (diffDays === 1) {
    return "Yesterday";
  }

  if (diffDays < 7) {
    if (options.verbose) {
      return `${diffDays} days ago`;
    }
    return `${diffDays}d ago`;
  }

  try {
    return date.toLocaleDateString(undefined, { month: "short", day: "numeric" });
  } catch {
    return "—";
  }
}

/**
 * Formats a UTC timestamp into a human-readable local date and time string
 * based on the user's browser timezone (e.g., "Nov 18, 2026, 11:22 AM").
 * Ideal for tooltip titles and audit inspection.
 */
export function formatExactLocalDateTime(dateInput: unknown): string {
  const date = parseUtcTimestamp(dateInput);
  if (!date) return "—";

  return formatDisplayDateTime(date, {
    includeSeconds: true,
    includeTimezoneLabel: true,
    timeZone: DEFAULT_APP_TIMEZONE,
  });
}

/**
 * Lightweight React hook that triggers a re-render at a set interval (default 30 seconds)
 * to keep displayed relative-time labels fresh without full page refetches.
 */
export function useLiveRelativeTime(intervalMs: number = 30000): number {
  const [tick, setTick] = useState(0);

  useEffect(() => {
    const timer = setInterval(() => {
      setTick((prev) => prev + 1);
    }, intervalMs);

    return () => clearInterval(timer);
  }, [intervalMs]);

  return tick;
}

export interface DateTimeAmPmOptions {
  /** If true and time is midnight (00:00), treats it as end-of-day 11:59 PM */
  isEndDate?: boolean;
  /** Whether to include time with AM/PM (default: true) */
  includeTime?: boolean;
  /** Custom fallback string when input is null/invalid (default: "—") */
  fallback?: string;
}

/**
 * Formats a date string (ISO, calendar date, or timestamp) into a clean, human-readable
 * date and time representation with 12-hour AM/PM (e.g. "Oct 31, 2026, 12:00 AM").
 *
 * Guarantees:
 * - Timezone-safe parsing: Never shifts calendar dates due to UTC/local browser timezone offset.
 * - Handles raw ISO strings with 'T00:00:00' cleanly.
 * - If `isEndDate: true` and the time is midnight 00:00:00, renders as inclusive end of day "11:59 PM".
 * - Never returns "Invalid Date" or "NaN". Returns fallback ("—") on invalid inputs.
 */
export function formatDateTimeAmPm(
  dateInput: unknown,
  options: DateTimeAmPmOptions = {}
): string {
  const fallback = options.fallback ?? "—";
  if (dateInput === null || dateInput === undefined || dateInput === "") {
    return fallback;
  }

  const MONTH_NAMES = [
    "Jan", "Feb", "Mar", "Apr", "May", "Jun",
    "Jul", "Aug", "Sep", "Oct", "Nov", "Dec",
  ];

  let year: number;
  let month: number;
  let day: number;
  let hours = 0;
  let minutes = 0;

  if (typeof dateInput === "string") {
    const trimmed = dateInput.trim();
    if (!trimmed) return fallback;

    // Fast-path match for YYYY-MM-DD or YYYY-MM-DDTHH:mm:ss without timezone shift
    const match = trimmed.match(/^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2}))?)?/);
    if (match) {
      year = parseInt(match[1], 10);
      month = parseInt(match[2], 10);
      day = parseInt(match[3], 10);
      hours = match[4] !== undefined ? parseInt(match[4], 10) : 0;
      minutes = match[5] !== undefined ? parseInt(match[5], 10) : 0;
    } else {
      const d = new Date(trimmed);
      if (isNaN(d.getTime())) return fallback;
      year = d.getFullYear();
      month = d.getMonth() + 1;
      day = d.getDate();
      hours = d.getHours();
      minutes = d.getMinutes();
    }
  } else if (dateInput instanceof Date) {
    if (isNaN(dateInput.getTime())) return fallback;
    year = dateInput.getFullYear();
    month = dateInput.getMonth() + 1;
    day = dateInput.getDate();
    hours = dateInput.getHours();
    minutes = dateInput.getMinutes();
  } else if (typeof dateInput === "number") {
    const d = new Date(dateInput);
    if (isNaN(d.getTime())) return fallback;
    year = d.getFullYear();
    month = d.getMonth() + 1;
    day = d.getDate();
    hours = d.getHours();
    minutes = d.getMinutes();
  } else {
    return fallback;
  }

  // If this is marked as an inclusive end date and hours/minutes are at midnight 00:00,
  // represent it as the end of that day (11:59 PM).
  if (options.isEndDate && hours === 0 && minutes === 0) {
    hours = 23;
    minutes = 59;
  }

  const monthStr = MONTH_NAMES[month - 1] || String(month);
  const padMin = String(minutes).padStart(2, "0");
  const period = hours >= 12 ? "PM" : "AM";
  const displayHours = hours % 12 === 0 ? 12 : hours % 12;

  if (options.includeTime === false) {
    return `${monthStr} ${day}, ${year}`;
  }

  return `${monthStr} ${day}, ${year}, ${displayHours}:${padMin} ${period}`;
}

/**
 * Formats a period date range (start date to end date) with AM/PM formatting.
 * Example: "Oct 31, 2026, 12:00 AM to Nov 29, 2026, 11:59 PM"
 */
export function formatPeriodDateTimeRange(
  startDate: unknown,
  endDate: unknown,
  separator: string = " to "
): string {
  if (!startDate && !endDate) return "—";
  const startStr = formatDateTimeAmPm(startDate, { isEndDate: false });
  const endStr = formatDateTimeAmPm(endDate, { isEndDate: true });
  return `${startStr}${separator}${endStr}`;
}
