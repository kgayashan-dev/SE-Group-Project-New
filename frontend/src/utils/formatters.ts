/**
 * Unified Enterprise Number & Quantity Formatting Utilities
 * 
 * Rules enforced:
 * - Whole-number counts without decimal places (e.g., "22 employees", "5 records", "22 scheduled days").
 * - Preserve meaningful fractions for leave days, worked days, and hours (e.g., "0.5 days", "7.5 hours")
 *   without forcing a trailing .0 on whole values.
 * - Currency with 2 decimal places and the correct currency symbol (e.g., "LKR 1,000.25", "LKR 0.00").
 * - Percentages and multipliers formatted according to actual precision without unnecessary trailing zeros
 *   (e.g., "5%", "12.5%", "1.5x").
 */

export function formatCount(value: number | string | null | undefined): string {
  if (value === null || value === undefined || value === "") return "0";
  const num = typeof value === "number" ? value : Number(value);
  if (isNaN(num)) return "0";
  return new Intl.NumberFormat("en-US", {
    maximumFractionDigits: 0,
  }).format(Math.round(num));
}

export function formatQuantity(
  value: number | string | null | undefined,
  maxDecimals: number = 2
): string {
  if (value === null || value === undefined || value === "") return "0";
  const num = typeof value === "number" ? value : Number(value);
  if (isNaN(num)) return "0";
  return new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 0,
    maximumFractionDigits: maxDecimals,
  }).format(num);
}

export function formatDays(
  value: number | string | null | undefined,
  unit?: "short" | "long" | "none"
): string {
  const qty = formatQuantity(value, 2);
  if (!unit || unit === "none") return qty;
  const num = typeof value === "number" ? value : Number(value);
  if (unit === "short") return `${qty} d`;
  return `${qty} ${num === 1 || num === 0.5 ? "day" : "days"}`;
}

export function formatHours(
  value: number | string | null | undefined,
  unit?: "short" | "long" | "none"
): string {
  const qty = formatQuantity(value, 2);
  if (!unit || unit === "none") return qty;
  const num = typeof value === "number" ? value : Number(value);
  if (unit === "short") return `${qty}h`;
  return `${qty} ${num === 1 || num === 0.5 ? "hr" : "hrs"}`;
}

export function formatMinutes(
  value: number | string | null | undefined,
  unit?: "short" | "long" | "none"
): string {
  const cnt = formatCount(value);
  if (!unit || unit === "none") return cnt;
  return `${cnt} mins`;
}

export function formatCurrency(
  value: number | string | null | undefined,
  currency: string = "LKR",
  options?: { showSymbol?: boolean }
): string {
  if (value === null || value === undefined || value === "") {
    return options?.showSymbol === false ? "0.00" : `${currency} 0.00`;
  }

  let num: number;
  let detectedCurrency = currency;

  if (typeof value === "number") {
    num = value;
  } else {
    const str = String(value).trim();
    if (!str) return options?.showSymbol === false ? "0.00" : `${currency} 0.00`;

    // Match leading currency prefix (e.g. "LKR", "LKR LKR", "Rs.", "$") followed by amount
    // Handles strings that may already have currency prefixes or multiple accidental prefixes
    const prefixMatch = str.match(/^((?:[A-Za-z$€£¥.]+\s*)+)(-?[\d,]+(?:\.\d+)?)$/);
    if (prefixMatch) {
      const candidateCode = prefixMatch[1].trim().split(/\s+/)[0];
      if (candidateCode && /^[A-Za-z]{3}$/i.test(candidateCode)) {
        detectedCurrency = candidateCode.toUpperCase();
      }
      num = Number(prefixMatch[2].replace(/,/g, ""));
    } else {
      const cleaned = str.replace(/^[A-Za-z$€£¥.\s]+/, "").replace(/,/g, "");
      num = Number(cleaned);
    }
  }

  if (isNaN(num)) {
    return options?.showSymbol === false ? "0.00" : `${currency} 0.00`;
  }

  const formatted = new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(num);

  const finalCurrency = currency || detectedCurrency || "LKR";
  return options?.showSymbol === false ? formatted : `${finalCurrency} ${formatted}`;
}

export function formatPercentage(
  value: number | string | null | undefined,
  maxDecimals: number = 4
): string {
  if (value === null || value === undefined || value === "") return "0%";
  const num = typeof value === "number" ? value : Number(value);
  if (isNaN(num)) return "0%";
  const formatted = new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 0,
    maximumFractionDigits: maxDecimals,
  }).format(num);
  return `${formatted}%`;
}

export function formatMultiplier(
  value: number | string | null | undefined,
  maxDecimals: number = 2
): string {
  if (value === null || value === undefined || value === "") return "1x";
  const num = typeof value === "number" ? value : Number(value);
  if (isNaN(num)) return "1x";
  const formatted = new Intl.NumberFormat("en-US", {
    minimumFractionDigits: 0,
    maximumFractionDigits: maxDecimals,
  }).format(num);
  return `${formatted}x`;
}

export {
  formatDateTimeAmPm,
  formatPeriodDateTimeRange,
  formatDisplayDate,
  formatDisplayDateTime,
  formatDisplayTime,
} from "./datetime";
export type { DateTimeAmPmOptions } from "./datetime";
