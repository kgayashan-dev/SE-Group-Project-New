"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import {
  ArrowRight,
  CalendarDays,
  ChevronLeft,
  ChevronRight,
  Info,
  RefreshCw,
  AlertTriangle,
  Sparkles,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";

export interface CalendarEvent {
  eventId: string;
  eventType: "APPROVED_LEAVE" | "HOLIDAY" | string;
  eventDate: string; // yyyy-MM-dd
  title: string;
  // Leave fields
  leaveRequestId?: number;
  requestNumber?: string;
  leaveTypeId?: number;
  leaveTypeCode?: string;
  duration?: number;
  isHalfDay?: boolean;
  halfDayPeriod?: string | null;
  status?: string;
  cancellationStatus?: string | null;
  isCancellationPending?: boolean;
  isHolidayOverlap?: boolean;
  isNonChargeable?: boolean;
  overlappingHolidayTitle?: string | null;
  // Holiday fields
  holidayId?: number;
  holidayType?: string;
  sourceType?: string;
  isBankHoliday?: boolean;
  isPublicHoliday?: boolean;
  isMercantileHoliday?: boolean;
  isRecurring?: boolean;
  description?: string | null;
  colorKey: string;
}

export interface CalendarSummary {
  approvedLeaveDays: number;
  pastLeaveDays: number;
  upcomingLeaveDays: number;
  holidayCount: number;
}

export interface DashboardCalendarResponse {
  success: boolean;
  isLinkedToEmployee: boolean;
  message?: string;
  dateFrom: string;
  dateTo: string;
  events: CalendarEvent[];
  summary: CalendarSummary;
}

interface DashboardHolidayCalendarProps {
  canManage?: boolean;
}

const WEEKDAYS = ["Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"];
const MONTHS = [
  "January",
  "February",
  "March",
  "April",
  "May",
  "June",
  "July",
  "August",
  "September",
  "October",
  "November",
  "December",
];

function dateKey(year: number, month: number, day: number): string {
  return `${year}-${String(month + 1).padStart(2, "0")}-${String(day).padStart(2, "0")}`;
}

function formatReadableDate(isoDate: string): string {
  if (!isoDate || !isoDate.includes("-")) return isoDate;
  const parts = isoDate.split("-");
  const y = Number(parts[0]);
  const m = Number(parts[1]) - 1;
  const d = Number(parts[2]);
  if (isNaN(y) || isNaN(m) || isNaN(d)) return isoDate;
  const dt = new Date(y, m, d);
  return dt.toLocaleDateString("en-US", {
    weekday: "long",
    year: "numeric",
    month: "long",
    day: "numeric",
  });
}

export default function DashboardHolidayCalendar({
  canManage = false,
}: DashboardHolidayCalendarProps) {
  const today = useMemo(() => new Date(), []);
  const todayKey = useMemo(
    () => dateKey(today.getFullYear(), today.getMonth(), today.getDate()),
    [today]
  );

  const [viewDate, setViewDate] = useState(
    () => new Date(today.getFullYear(), today.getMonth(), 1)
  );
  const [selectedDate, setSelectedDate] = useState<string>(todayKey);
  const [events, setEvents] = useState<CalendarEvent[]>([]);
  const [summary, setSummary] = useState<CalendarSummary>({
    approvedLeaveDays: 0,
    pastLeaveDays: 0,
    upcomingLeaveDays: 0,
    holidayCount: 0,
  });
  const [isLinkedToEmployee, setIsLinkedToEmployee] = useState<boolean>(true);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadKey, setReloadKey] = useState<number>(0);

  const year = viewDate.getFullYear();
  const month = viewDate.getMonth();

  // Load calendar events for the active year (cached across months of the same year)
  useEffect(() => {
    let ignore = false;
    async function loadCalendar() {
      setLoading(true);
      setError(null);
      try {
        const dateFrom = `${year}-01-01`;
        const dateTo = `${year}-12-31`;
        const url = `${getApiBaseUrl()}/api/LeaveRequest/GetMyDashboardCalendar?dateFrom=${dateFrom}&dateTo=${dateTo}`;

        const res = await fetch(url, {
          method: "GET",
          credentials: "include",
          headers: {
            Accept: "application/json",
          },
        });

        if (!res.ok) {
          throw new Error("Unable to load leave and holiday calendar.");
        }

        const data: DashboardCalendarResponse = await res.json();
        if (!ignore) {
          if (data && data.success) {
            setEvents(Array.isArray(data.events) ? data.events : []);
            if (data.summary) {
              setSummary(data.summary);
            }
            setIsLinkedToEmployee(data.isLinkedToEmployee ?? true);
            setError(null);
          } else {
            setError(data?.message || "Failed to load calendar data.");
          }
        }
      } catch {
        if (!ignore) {
          setError("Personal calendar data is currently unavailable.");
        }
      } finally {
        if (!ignore) {
          setLoading(false);
        }
      }
    }

    void loadCalendar();
    return () => {
      ignore = true;
    };
  }, [year, reloadKey]);

  // Group events by YYYY-MM-DD
  const eventsByDate = useMemo(() => {
    const map = new Map<string, CalendarEvent[]>();
    for (const ev of events) {
      const key = ev.eventDate;
      const current = map.get(key) ?? [];
      current.push(ev);
      map.set(key, current);
    }
    return map;
  }, [events]);

  // Calendar grid calculation
  const cells = useMemo(() => {
    const firstDayIndex = new Date(year, month, 1).getDay();
    const daysInMonth = new Date(year, month + 1, 0).getDate();
    const items: (number | null)[] = [];
    for (let i = 0; i < firstDayIndex; i++) items.push(null);
    for (let d = 1; d <= daysInMonth; d++) items.push(d);
    return items;
  }, [year, month]);

  const moveMonth = (delta: number) => {
    const next = new Date(year, month + delta, 1);
    setViewDate(next);
    setSelectedDate(dateKey(next.getFullYear(), next.getMonth(), 1));
  };

  const jumpToToday = () => {
    const now = new Date();
    setViewDate(new Date(now.getFullYear(), now.getMonth(), 1));
    setSelectedDate(todayKey);
  };

  // Selected date events
  const selectedEvents = useMemo(
    () => eventsByDate.get(selectedDate) ?? [],
    [eventsByDate, selectedDate]
  );

  const selectedLeaves = useMemo(
    () => selectedEvents.filter((e) => e.eventType === "APPROVED_LEAVE"),
    [selectedEvents]
  );

  const selectedHolidays = useMemo(
    () => selectedEvents.filter((e) => e.eventType === "HOLIDAY"),
    [selectedEvents]
  );

  const hasOverlap = selectedLeaves.length > 0 && selectedHolidays.length > 0;

  // Month-level counters
  const monthLeaveDays = useMemo(() => {
    let total = 0;
    const prefix = `${year}-${String(month + 1).padStart(2, "0")}`;
    for (const [key, evList] of eventsByDate.entries()) {
      if (key.startsWith(prefix)) {
        for (const ev of evList) {
          if (ev.eventType === "APPROVED_LEAVE" && !ev.isNonChargeable) {
            total += Number(ev.duration || 0);
          }
        }
      }
    }
    return total;
  }, [eventsByDate, year, month]);

  const monthHolidayCount = useMemo(() => {
    const set = new Set<number>();
    const prefix = `${year}-${String(month + 1).padStart(2, "0")}`;
    for (const [key, evList] of eventsByDate.entries()) {
      if (key.startsWith(prefix)) {
        for (const ev of evList) {
          if (ev.eventType === "HOLIDAY" && ev.holidayId) {
            set.add(ev.holidayId);
          }
        }
      }
    }
    return set.size;
  }, [eventsByDate, year, month]);

  return (
    <section
      className="overflow-hidden rounded-xl border border-slate-200 bg-white shadow-xs"
      aria-label="My Leave & Holiday Calendar"
    >
      {/* Card Header */}
      <div className="flex items-center justify-between border-b border-slate-100 px-3.5 py-3">
        <div>
          <h2 className="flex items-center gap-1.5 text-xs font-bold uppercase tracking-wider text-slate-800">
            <CalendarDays className="h-4 w-4 text-blue-600" />
            My Leave & Holiday Calendar
          </h2>
          <p className="mt-0.5 text-[11px] text-slate-500">
            {isLinkedToEmployee && summary.approvedLeaveDays > 0
              ? `${summary.approvedLeaveDays} approved leave days (${year}) • ${summary.holidayCount} holidays`
              : "Approved leaves & official holidays"}
          </p>
        </div>
        <div className="flex items-center gap-2">
          {canManage && (
            <Link
              href="/main/hr/holidays"
              className="flex items-center gap-1 rounded-md bg-slate-50 px-2 py-1 text-[11px] font-semibold text-blue-700 hover:bg-blue-50 hover:text-blue-900 transition-colors"
            >
              Holidays <ArrowRight className="h-3 w-3" />
            </Link>
          )}
        </div>
      </div>

      <div className="p-3.5">
        {/* Unlinked employee banner */}
        {!isLinkedToEmployee && (
          <div className="mb-3 flex items-start gap-2 rounded-lg border border-amber-200 bg-amber-50 p-2 text-xs text-amber-800">
            <Info className="h-4 w-4 shrink-0 text-amber-600 mt-0.5" />
            <p>
              No employee profile is linked to this account, so personal leave
              cannot be displayed.
            </p>
          </div>
        )}

        {/* Month Navigation & Counters */}
        <div className="mb-2.5 flex items-center justify-between">
          <div className="flex items-center gap-1">
            <button
              type="button"
              onClick={() => moveMonth(-1)}
              className="rounded-md p-1.5 text-slate-500 hover:bg-slate-100 transition-colors"
              aria-label="Previous month"
            >
              <ChevronLeft className="h-4 w-4" />
            </button>
            <button
              type="button"
              onClick={jumpToToday}
              className="rounded-md border border-slate-200 px-2 py-1 text-[10px] font-semibold text-slate-600 hover:bg-slate-50 transition-colors"
            >
              Today
            </button>
          </div>

          <div className="text-center">
            <p className="text-xs font-bold text-slate-800">
              {MONTHS[month]} {year}
            </p>
            <div className="flex items-center justify-center gap-2 text-[10px] font-medium text-slate-500">
              <span className="text-blue-700 font-semibold">
                {monthLeaveDays} leave {monthLeaveDays === 1 ? "day" : "days"}
              </span>
              <span>•</span>
              <span className="text-amber-700 font-semibold">
                {monthHolidayCount} {monthHolidayCount === 1 ? "holiday" : "holidays"}
              </span>
            </div>
          </div>

          <button
            type="button"
            onClick={() => moveMonth(1)}
            className="rounded-md p-1.5 text-slate-500 hover:bg-slate-100 transition-colors"
            aria-label="Next month"
          >
            <ChevronRight className="h-4 w-4" />
          </button>
        </div>

        {/* Days of week */}
        <div className="grid grid-cols-7 text-center">
          {WEEKDAYS.map((day, idx) => (
            <div
              key={day}
              className={`pb-1.5 text-[10px] font-bold ${
                idx === 0
                  ? "text-rose-500"
                  : idx === 6
                  ? "text-indigo-500"
                  : "text-slate-400"
              }`}
            >
              {day}
            </div>
          ))}

          {/* Month Days */}
          {cells.map((day, index) => {
            if (!day) return <div key={`empty-${index}`} className="h-8" />;
            const dayOfWeek = index % 7;
            const isSunday = dayOfWeek === 0;
            const isSaturday = dayOfWeek === 6;
            const key = dateKey(year, month, day);
            const dayEvents = eventsByDate.get(key) ?? [];
            const dayLeaves = dayEvents.filter(
              (e) => e.eventType === "APPROVED_LEAVE"
            );
            const dayHolidays = dayEvents.filter((e) => e.eventType === "HOLIDAY");
            const hasLeaves = dayLeaves.length > 0;
            const hasHols = dayHolidays.length > 0;
            const isOverlap = hasLeaves && hasHols;
            const isToday = key === todayKey;
            const isSelected = key === selectedDate;

            // Flags for leave styling
            const isHalfDay = dayLeaves.some((l) => l.isHalfDay);
            const isCancellationPending = dayLeaves.some(
              (l) => l.isCancellationPending
            );
            const isUpcoming = dayLeaves.some(
              (l) => l.colorKey === "LEAVE_UPCOMING"
            );

            // Title tooltip
            const tooltipParts = [
              ...dayLeaves.map(
                (l) =>
                  `${l.title} (${l.duration}d)${
                    l.isCancellationPending ? " [Recall Pending]" : ""
                  }`
              ),
              ...dayHolidays.map((h) => h.title),
            ];

            return (
              <button
                key={key}
                type="button"
                onClick={() => setSelectedDate(key)}
                className={`relative mx-auto flex h-8 w-8 items-center justify-center rounded-lg text-[11px] font-semibold transition-colors ${
                  isSelected
                    ? "bg-slate-900 text-white shadow-xs"
                    : isToday
                    ? "bg-blue-50 text-blue-700 ring-1 ring-blue-300 font-bold"
                    : isSunday
                    ? "bg-rose-50/80 text-rose-600 hover:bg-rose-100/80"
                    : isSaturday
                    ? "bg-indigo-50/70 text-indigo-600 hover:bg-indigo-100/80"
                    : "text-slate-700 hover:bg-slate-100"
                }`}
                title={tooltipParts.join(" • ") || undefined}
              >
                {day}

                {/* Day status indicator dots */}
                <span className="absolute bottom-0.5 flex items-center justify-center gap-0.5">
                  {isOverlap ? (
                    <>
                      <span className="h-1.5 w-1.5 rounded-full bg-blue-600" />
                      <span className="h-1.5 w-1.5 rounded-full bg-amber-500" />
                    </>
                  ) : hasLeaves ? (
                    <span
                      className={`h-1.5 w-1.5 rounded-full ${
                        isCancellationPending
                          ? "bg-rose-500 ring-1 ring-rose-200 animate-pulse"
                          : isHalfDay
                          ? "bg-purple-600"
                          : isUpcoming
                          ? "bg-teal-500"
                          : "bg-blue-600"
                      }`}
                    />
                  ) : hasHols ? (
                    <span className="h-1.5 w-1.5 rounded-full bg-amber-500" />
                  ) : null}
                </span>
              </button>
            );
          })}
        </div>

        {/* Selected Date Details Panel */}
        <div className="mt-3 min-h-20 rounded-lg border border-slate-200 bg-slate-50/70 p-2.5">
          <div className="mb-1.5 flex items-center justify-between border-b border-slate-200/70 pb-1">
            <span className="text-[11px] font-bold text-slate-800">
              {formatReadableDate(selectedDate)}
            </span>
            {selectedDate === todayKey && (
              <span className="rounded bg-blue-100 px-1.5 py-0.5 text-[9px] font-bold text-blue-800">
                Today
              </span>
            )}
          </div>

          {loading ? (
            <div className="flex items-center gap-2 py-3 text-slate-500 text-xs">
              <RefreshCw className="h-3.5 w-3.5 animate-spin text-blue-600" />
              <span>Loading calendar events…</span>
            </div>
          ) : error ? (
            <div className="flex items-center justify-between py-1 text-xs text-rose-600">
              <span>{error}</span>
              <button
                type="button"
                onClick={() => setReloadKey((v) => v + 1)}
                className="flex items-center gap-1 font-semibold text-rose-700 hover:text-rose-900 underline"
              >
                <RefreshCw className="h-3 w-3" /> Retry
              </button>
            </div>
          ) : selectedEvents.length > 0 ? (
            <div className="space-y-1.5">
              {/* Overlap notice */}
              {hasOverlap && (
                <div className="flex items-center gap-1.5 rounded-md border border-amber-200 bg-amber-50 px-2 py-1 text-[10px] font-medium text-amber-900">
                  <Sparkles className="h-3.5 w-3.5 shrink-0 text-amber-600" />
                  <span>
                    Leave overlaps an official holiday. The holiday is
                    non-chargeable to your leave balance.
                  </span>
                </div>
              )}

              {/* Leave details */}
              {selectedLeaves.map((l) => (
                <div
                  key={l.eventId}
                  className="flex items-start justify-between gap-2 rounded-md border border-blue-200/80 bg-white p-2 text-xs shadow-2xs"
                >
                  <div className="space-y-0.5">
                    <div className="flex items-center gap-1.5">
                      <span className="font-bold text-slate-900">
                        {l.title}
                      </span>
                      {l.isHalfDay && (
                        <span className="rounded bg-purple-100 px-1.5 py-0.5 text-[9px] font-bold text-purple-700">
                          Half Day (
                          {l.halfDayPeriod === "FIRST_HALF"
                            ? "Morning"
                            : "Afternoon"}
                          )
                        </span>
                      )}
                      {l.isCancellationPending && (
                        <span className="flex items-center gap-1 rounded bg-rose-100 px-1.5 py-0.5 text-[9px] font-bold text-rose-700">
                          <AlertTriangle className="h-2.5 w-2.5" />
                          Cancellation Pending
                        </span>
                      )}
                    </div>
                    <div className="flex items-center gap-2 text-[10px] text-slate-500">
                      <span>Ref: {l.requestNumber || l.leaveRequestId}</span>
                      <span>•</span>
                      <span>
                        Charge:{" "}
                        <strong className="text-slate-700">
                          {l.isNonChargeable
                            ? "0.0 days (Holiday)"
                            : `${l.duration} day${
                                l.duration === 1 ? "" : "s"
                              }`}
                        </strong>
                      </span>
                    </div>
                  </div>
                  <span className="shrink-0 rounded bg-emerald-100 px-1.5 py-0.5 text-[9px] font-bold text-emerald-800">
                    Approved
                  </span>
                </div>
              ))}

              {/* Holiday details */}
              {selectedHolidays.map((h) => (
                <div
                  key={h.eventId}
                  className="flex items-start justify-between gap-2 rounded-md border border-amber-200/80 bg-white p-2 text-xs shadow-2xs"
                >
                  <div className="space-y-0.5">
                    <div className="flex items-center gap-1.5">
                      <span className="font-bold text-slate-900">
                        {h.title}
                      </span>
                      {h.isHalfDay && (
                        <span className="rounded bg-amber-100 px-1.5 py-0.5 text-[9px] font-bold text-amber-800">
                          Half Day
                        </span>
                      )}
                      {h.isRecurring && (
                        <span className="rounded bg-slate-100 px-1.5 py-0.5 text-[9px] font-medium text-slate-600">
                          Annual
                        </span>
                      )}
                    </div>
                    {h.description && (
                      <p className="text-[10px] text-slate-500">
                        {h.description}
                      </p>
                    )}
                  </div>
                  <span className="shrink-0 rounded bg-amber-100 px-1.5 py-0.5 text-[9px] font-bold text-amber-800">
                    {h.holidayType || "HOLIDAY"}
                  </span>
                </div>
              ))}
            </div>
          ) : (
            <p className="py-2 text-center text-xs text-slate-400">
              No leave or holiday on this date.
            </p>
          )}
        </div>

        {/* Legend */}
        <div className="mt-3 flex flex-wrap items-center justify-between gap-2 border-t border-slate-100 pt-2 text-[10px] text-slate-500">
          <span className="flex items-center gap-1">
            <span className="h-2 w-2 rounded-full bg-blue-600" /> Leave
          </span>
          <span className="flex items-center gap-1">
            <span className="h-2 w-2 rounded-full bg-amber-500" /> Holiday
          </span>
          <span className="flex items-center gap-1">
            <span className="h-2 w-2 rounded-full bg-purple-600" /> Half-Day
          </span>
          <span className="flex items-center gap-1">
            <span className="h-2 w-2 rounded-full bg-teal-500" /> Upcoming
          </span>
          <span className="flex items-center gap-1">
            <span className="flex gap-0.5">
              <span className="h-2 w-2 rounded-full bg-blue-600" />
              <span className="h-2 w-2 rounded-full bg-amber-500" />
            </span>{" "}
            Overlap
          </span>
          <span className="flex items-center gap-1">
            <span className="h-2.5 w-2.5 rounded bg-indigo-100 border border-indigo-300" /> Sat
          </span>
          <span className="flex items-center gap-1">
            <span className="h-2.5 w-2.5 rounded bg-rose-100 border border-rose-300" /> Sun
          </span>
        </div>
      </div>
    </section>
  );
}

// Named alias export for reusable imports
export { DashboardHolidayCalendar as DashboardLeaveHolidayCalendar };
