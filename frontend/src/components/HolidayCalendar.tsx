"use client";
// Provides the reusable holiday calendar interface used across the frontend.

import { useState, useMemo, useRef } from "react";
import {
  ChevronLeft,
  ChevronRight,
  Calendar as CalendarIcon,
  Plus,
  Eye,
  Edit2,
  Power,
  Clock,
  Repeat,
  DownloadCloud,
  Globe,
  FileSpreadsheet,
  AlertCircle,
  X,
  ChevronDown,
  ChevronUp,
  Info,
  CalendarDays,
  User,
  ArrowRight,
  AlertTriangle,
  Sparkles,
  Trash2,
} from "lucide-react";

export interface Holiday {
  holidayID: number;
  holidayCode: string | null;
  holidayName: string;
  holidayDate: string; // YYYY-MM-DD
  holidayType: string; // PUBLIC, COMPANY, MERCANTILE, OPTIONAL, BANK
  description: string | null;
  isHalfDay: boolean;
  halfDayPeriod: string | null; // FIRST_HALF, SECOND_HALF
  isRecurring: boolean;
  applicableYear: number | null;
  isActive: boolean;
  createdDate: string | null;
  createdBy: string | null;
  updatedDate: string | null;
  updatedBy: string | null;
  isBankHoliday?: boolean;
  isPublicHoliday?: boolean;
  isMercantileHoliday?: boolean;
  sourceType?: string;
  sourceUrl?: string | null;
  externalKey?: string | null;
  sourceYear?: number | null;
  lastImportedDate?: string | null;
  importBatchId?: number | null;
  isManuallyModified?: boolean;
}

export interface CalendarPreviewCandidate {
  date: string; // YYYY-MM-DD
  name: string;
  sourceType: string; // CBSL, INDUWARA, CSV, JSON
  isBankHoliday: boolean;
  isPublicHoliday: boolean;
  isMercantileHoliday: boolean;
  status: string; // NEW, EXACT_MATCH, UPDATE_AVAILABLE, MANUAL_CONFLICT, etc.
  isSelected: boolean;
  action?: string; // IMPORT, OVERWRITE, MERGE, SKIP
}

export interface HolidayCalendarProps {
  holidays: Holiday[];
  previewCandidates?: CalendarPreviewCandidate[];
  activeTab?: "custom" | "cbsl";
  loading?: boolean;
  apiError?: string | null;
  onRefresh?: () => void;
  selectedDate: string | null;
  onSelectDate: (dateStr: string | null) => void;
  onAddHoliday: (dateStr: string) => void;
  onViewHoliday: (holiday: Holiday) => void;
  onEditHoliday: (holiday: Holiday) => void;
  onToggleStatus?: (holiday: Holiday) => void;
  onDeleteHoliday?: (holiday: Holiday) => void;
  onLocatePreviewItem?: (dateStr: string) => void;
  weeklyHolidayIndices?: number[];
  canManage?: boolean;
  filterYear?: string;
  onYearChange?: (year: number) => void;
  filterStatus?: string;
  filterType?: string;
  searchQuery?: string;
}

const MONTH_NAMES = [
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

const WEEKDAY_NAMES = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

/**
 * Parses a "YYYY-MM-DD" string into local calendar numbers without UTC timezone conversion.
 */
function parseDateParts(dateStr: string): { year: number; month: number; day: number } | null {
  if (!dateStr || !dateStr.includes("-")) return null;
  const parts = dateStr.split("-");
  if (parts.length < 3) return null;
  const y = parseInt(parts[0], 10);
  const m = parseInt(parts[1], 10);
  const d = parseInt(parts[2], 10);
  if (isNaN(y) || isNaN(m) || isNaN(d)) return null;
  return { year: y, month: m, day: d };
}

/**
 * Returns today's local date string "YYYY-MM-DD".
 */
function getLocalTodayString(): string {
  const now = new Date();
  const y = now.getFullYear();
  const m = String(now.getMonth() + 1).padStart(2, "0");
  const d = String(now.getDate()).padStart(2, "0");
  return `${y}-${m}-${d}`;
}

/**
 * Formats calendar parts into "YYYY-MM-DD".
 */
function toDateString(year: number, monthIndex: number, day: number): string {
  const m = String(monthIndex + 1).padStart(2, "0");
  const d = String(day).padStart(2, "0");
  return `${year}-${m}-${d}`;
}

/**
 * Safe display string for date.
 */
function formatLongDate(dateStr: string): string {
  const parts = parseDateParts(dateStr);
  if (!parts) return dateStr;
  const d = new Date(parts.year, parts.month - 1, parts.day);
  return d.toLocaleDateString("en-US", {
    weekday: "long",
    year: "numeric",
    month: "long",
    day: "numeric",
  });
}

/**
 * Checks if a holiday matches a target date string.
 * Supports direct match and recurring holidays (matching MM-DD).
 */
function holidayMatchesDate(h: Holiday, targetDateStr: string): boolean {
  if (!h.holidayDate) return false;
  if (h.holidayDate === targetDateStr) return true;
  if (h.isRecurring) {
    const hParts = parseDateParts(h.holidayDate);
    const tParts = parseDateParts(targetDateStr);
    if (hParts && tParts && hParts.month === tParts.month && hParts.day === tParts.day) {
      return true;
    }
  }
  return false;
}

// Renders the holiday calendar interface and coordinates its data and user interactions.
export default function HolidayCalendar({
  holidays,
  previewCandidates = [],
  activeTab = "custom",
  loading = false,
  apiError = null,
  onRefresh,
  selectedDate,
  onSelectDate,
  onAddHoliday,
  onViewHoliday,
  onEditHoliday,
  onToggleStatus,
  onDeleteHoliday,
  onLocatePreviewItem,
  canManage = true,
  filterYear = "ALL",
  onYearChange,
  filterStatus = "ALL",
  filterType = "ALL",
  searchQuery = "",
  weeklyHolidayIndices,
}: HolidayCalendarProps) {
  const todayStr = useMemo(() => getLocalTodayString(), []);
  const todayParts = useMemo(() => parseDateParts(todayStr), [todayStr]);

  const weeklyHolidaySet = useMemo(() => {
    return new Set<number>(
      weeklyHolidayIndices && weeklyHolidayIndices.length > 0 ? weeklyHolidayIndices : [0]
    );
  }, [weeklyHolidayIndices]);

  // Initial calendar view: current year and month (or filtered year if set)
  const initialYear = filterYear !== "ALL" && !isNaN(Number(filterYear)) ? Number(filterYear) : todayParts?.year ?? 2026;
  const initialMonth = todayParts?.month ? todayParts.month - 1 : 9; // 0-based

  const [viewYear, setViewYear] = useState<number>(initialYear);
  const [viewMonth, setViewMonth] = useState<number>(initialMonth);
  const [isMobileCollapsed, setIsMobileCollapsed] = useState<boolean>(false);
  const [hoveredDate, setHoveredDate] = useState<string | null>(null);
  const [hoverPosition, setHoverPosition] = useState<{ x: number; y: number } | null>(null);
  const [isLegendExpanded, setIsLegendExpanded] = useState<boolean>(false);

  const containerRef = useRef<HTMLDivElement>(null);

  // Adjust viewYear synchronously during render when filterYear changes externally
  const [prevFilterYear, setPrevFilterYear] = useState<string>(filterYear);
  if (filterYear !== prevFilterYear) {
    setPrevFilterYear(filterYear);
    if (filterYear !== "ALL") {
      const num = Number(filterYear);
      if (!isNaN(num) && num >= 2000 && num <= 2100 && num !== viewYear) {
        setViewYear(num);
      }
    }
  }

  // Adjust viewYear and viewMonth synchronously during render when selectedDate changes externally
  const [prevSelectedDate, setPrevSelectedDate] = useState<string | null>(selectedDate);
  if (selectedDate !== prevSelectedDate) {
    setPrevSelectedDate(selectedDate);
    if (selectedDate) {
      const parts = parseDateParts(selectedDate);
      if (parts && (parts.year !== viewYear || parts.month - 1 !== viewMonth)) {
        setViewYear(parts.year);
        setViewMonth(parts.month - 1);
      }
    }
  }

  // Month Navigation
  const handlePrevMonth = () => {
    if (viewMonth === 0) {
      const newYear = viewYear - 1;
      setViewYear(newYear);
      setViewMonth(11);
      if (onYearChange && filterYear !== "ALL") onYearChange(newYear);
    } else {
      setViewMonth((m) => m - 1);
    }
  };

  // Handles the next month workflow.
  const handleNextMonth = () => {
    if (viewMonth === 11) {
      const newYear = viewYear + 1;
      setViewYear(newYear);
      setViewMonth(0);
      if (onYearChange && filterYear !== "ALL") onYearChange(newYear);
    } else {
      setViewMonth((m) => m + 1);
    }
  };

  // Handles the go to today workflow.
  const handleGoToToday = () => {
    if (todayParts) {
      setViewYear(todayParts.year);
      setViewMonth(todayParts.month - 1);
      onSelectDate(todayStr);
      if (onYearChange && filterYear !== "ALL" && filterYear !== String(todayParts.year)) {
        onYearChange(todayParts.year);
      }
    }
  };

  // Map saved holidays by date for current view
  const savedHolidaysByDate = useMemo(() => {
    const map = new Map<string, Holiday[]>();
    for (const h of holidays) {
      // In Custom tab, respect active/inactive filter
      if (activeTab === "custom") {
        if (filterStatus === "ACTIVE" && !h.isActive) continue;
        if (filterStatus === "INACTIVE" && h.isActive) continue;
        if (filterType !== "ALL" && h.holidayType !== filterType) continue;

        if (searchQuery.trim()) {
          const q = searchQuery.toLowerCase();
          const matchesName = h.holidayName.toLowerCase().includes(q);
          const matchesCode = h.holidayCode ? h.holidayCode.toLowerCase().includes(q) : false;
          if (!matchesName && !matchesCode) continue;
        }
      }

      // Check standard date
      if (h.holidayDate) {
        const currentList = map.get(h.holidayDate) || [];
        currentList.push(h);
        map.set(h.holidayDate, currentList);
      }

      // If recurring, populate target date in active viewYear
      if (h.isRecurring && h.holidayDate) {
        const parts = parseDateParts(h.holidayDate);
        if (parts) {
          const recurTargetDate = toDateString(viewYear, parts.month - 1, parts.day);
          if (recurTargetDate !== h.holidayDate) {
            const list = map.get(recurTargetDate) || [];
            if (!list.some((existing) => existing.holidayID === h.holidayID)) {
              list.push(h);
              map.set(recurTargetDate, list);
            }
          }
        }
      }
    }
    return map;
  }, [holidays, activeTab, filterStatus, filterType, searchQuery, viewYear]);

  // Map preview candidates by date
  const previewCandidatesByDate = useMemo(() => {
    const map = new Map<string, CalendarPreviewCandidate[]>();
    for (const c of previewCandidates) {
      if (!c.date) continue;
      const list = map.get(c.date) || [];
      list.push(c);
      map.set(c.date, list);
    }
    return map;
  }, [previewCandidates]);

  // Compute Calendar Grid Cells
  const calendarCells = useMemo(() => {
    // Number of days in current view month (handles leap years)
    const daysInCurrentMonth = new Date(viewYear, viewMonth + 1, 0).getDate();
    // First day of current month (0 = Sun, 1 = Mon, ..., 6 = Sat)
    const firstDayIndex = new Date(viewYear, viewMonth, 1).getDay();

    // Previous month filler
    const daysInPrevMonth = new Date(viewYear, viewMonth, 0).getDate();
    const prevMonthCells: Array<{
      dateStr: string;
      dayNumber: number;
      isCurrentMonth: boolean;
      isWeekend: boolean;
    }> = [];

    for (let i = firstDayIndex - 1; i >= 0; i--) {
      const d = daysInPrevMonth - i;
      const prevMonth = viewMonth === 0 ? 11 : viewMonth - 1;
      const prevYear = viewMonth === 0 ? viewYear - 1 : viewYear;
      const dateStr = toDateString(prevYear, prevMonth, d);
      const dayOfWeek = new Date(prevYear, prevMonth, d).getDay();
      prevMonthCells.push({
        dateStr,
        dayNumber: d,
        isCurrentMonth: false,
        isWeekend: weeklyHolidaySet.has(dayOfWeek),
      });
    }

    // Current month cells
    const currentMonthCells: Array<{
      dateStr: string;
      dayNumber: number;
      isCurrentMonth: boolean;
      isWeekend: boolean;
    }> = [];

    for (let d = 1; d <= daysInCurrentMonth; d++) {
      const dateStr = toDateString(viewYear, viewMonth, d);
      const dayOfWeek = new Date(viewYear, viewMonth, d).getDay();
      currentMonthCells.push({
        dateStr,
        dayNumber: d,
        isCurrentMonth: true,
        isWeekend: weeklyHolidaySet.has(dayOfWeek),
      });
    }

    // Next month filler
    const totalFilled = prevMonthCells.length + currentMonthCells.length;
    const remainingNeeded = totalFilled % 7 === 0 ? 0 : 7 - (totalFilled % 7);
    const nextMonthCells: Array<{
      dateStr: string;
      dayNumber: number;
      isCurrentMonth: boolean;
      isWeekend: boolean;
    }> = [];

    for (let d = 1; d <= remainingNeeded; d++) {
      const nextMonth = viewMonth === 11 ? 0 : viewMonth + 1;
      const nextYear = viewMonth === 11 ? viewYear + 1 : viewYear;
      const dateStr = toDateString(nextYear, nextMonth, d);
      const dayOfWeek = new Date(nextYear, nextMonth, d).getDay();
      nextMonthCells.push({
        dateStr,
        dayNumber: d,
        isCurrentMonth: false,
        isWeekend: weeklyHolidaySet.has(dayOfWeek),
      });
    }

    return [...prevMonthCells, ...currentMonthCells, ...nextMonthCells];
  }, [viewYear, viewMonth, weeklyHolidaySet]);

  // Selected Date Details
  const selectedDateSaved = useMemo(() => {
    if (!selectedDate) return [];
    return holidays.filter((h) => holidayMatchesDate(h, selectedDate));
  }, [selectedDate, holidays]);

  const selectedDateCandidates = useMemo(() => {
    if (!selectedDate) return [];
    return previewCandidatesByDate.get(selectedDate) || [];
  }, [selectedDate, previewCandidatesByDate]);

  // Month Statistics
  const monthStats = useMemo(() => {
    let savedCount = 0;
    let previewCount = 0;
    const daysInMonth = new Date(viewYear, viewMonth + 1, 0).getDate();

    for (let d = 1; d <= daysInMonth; d++) {
      const dateStr = toDateString(viewYear, viewMonth, d);
      const savedList = savedHolidaysByDate.get(dateStr) || [];
      const candidateList = previewCandidatesByDate.get(dateStr) || [];
      savedCount += savedList.length;
      previewCount += candidateList.length;
    }
    return { savedCount, previewCount };
  }, [viewYear, viewMonth, savedHolidaysByDate, previewCandidatesByDate]);

  // Popover content on hover
  const hoveredSaved = useMemo(() => {
    if (!hoveredDate) return [];
    return savedHolidaysByDate.get(hoveredDate) || [];
  }, [hoveredDate, savedHolidaysByDate]);

  const hoveredCandidates = useMemo(() => {
    if (!hoveredDate) return [];
    return previewCandidatesByDate.get(hoveredDate) || [];
  }, [hoveredDate, previewCandidatesByDate]);

  return (
    <div
      ref={containerRef}
      className="bg-white rounded-2xl border border-slate-200 shadow-2xs overflow-hidden flex flex-col"
    >
      {/* ------------------------------------------------------------------ */}
      {/* 1. Header with Month Navigator & Collapsible Toggle (for Mobile)    */}
      {/* ------------------------------------------------------------------ */}
      <div className="p-3 bg-gradient-to-r from-slate-50 to-white border-b border-slate-100 flex items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <div className="w-7 h-7 rounded-lg bg-blue-50 text-blue-600 flex items-center justify-center font-bold text-xs shadow-2xs border border-blue-100/60">
            <CalendarIcon className="w-3.5 h-3.5" />
          </div>
          <div>
            <div className="flex items-center gap-1.5">
              <h3 className="text-xs font-bold text-slate-900 tracking-tight">
                {MONTH_NAMES[viewMonth]} {viewYear}
              </h3>
              {monthStats.savedCount > 0 && (
                <span className="px-1.5 py-0.2 rounded-full text-[9px] font-semibold bg-blue-50 text-blue-700 border border-blue-200">
                  {monthStats.savedCount}
                </span>
              )}
              {monthStats.previewCount > 0 && (
                <span className="px-1.5 py-0.2 rounded-full text-[9px] font-semibold bg-amber-50 text-amber-800 border border-amber-300 border-dashed animate-pulse" title="Preview candidates">
                  +{monthStats.previewCount} preview
                </span>
              )}
            </div>
            <p className="text-[10px] text-slate-500 font-medium">
              {activeTab === "cbsl" ? "Shared Operational & Preview Calendar" : "Organizational Holiday Calendar"}
            </p>
          </div>
        </div>

        {/* Action Controls */}
        <div className="flex items-center gap-1">
          {/* Today Button */}
          <button
            type="button"
            onClick={handleGoToToday}
            className="px-2 py-0.5 text-[10px] font-semibold text-slate-700 hover:text-blue-700 bg-white hover:bg-blue-50 border border-slate-200 hover:border-blue-200 rounded-md shadow-2xs transition-colors"
            title="Jump to today"
          >
            Today
          </button>

          {/* Month Step Controls */}
          <div className="flex items-center bg-slate-100 rounded-lg p-0.5 border border-slate-200/70">
            <button
              type="button"
              onClick={handlePrevMonth}
              disabled={loading}
              className="p-1 text-slate-600 hover:text-slate-900 hover:bg-white rounded transition-colors disabled:opacity-40"
              title="Previous month"
              aria-label="Previous month"
            >
              <ChevronLeft className="w-3.5 h-3.5" />
            </button>
            <button
              type="button"
              onClick={handleNextMonth}
              disabled={loading}
              className="p-1 text-slate-600 hover:text-slate-900 hover:bg-white rounded transition-colors disabled:opacity-40"
              title="Next month"
              aria-label="Next month"
            >
              <ChevronRight className="w-3.5 h-3.5" />
            </button>
          </div>

          {/* Mobile Collapse Toggle (Hidden on Desktop) */}
          <button
            type="button"
            onClick={() => setIsMobileCollapsed((prev) => !prev)}
            className="lg:hidden p-1 text-slate-500 hover:text-slate-800 hover:bg-slate-100 rounded-md transition-colors"
            title={isMobileCollapsed ? "Expand calendar" : "Collapse calendar"}
            aria-expanded={!isMobileCollapsed}
          >
            {isMobileCollapsed ? <ChevronDown className="w-4 h-4" /> : <ChevronUp className="w-4 h-4" />}
          </button>
        </div>
      </div>

      {/* ------------------------------------------------------------------ */}
      {/* 2. Error Banner (if API failed)                                     */}
      {/* ------------------------------------------------------------------ */}
      {apiError && (
        <div className="p-2.5 bg-red-50 border-b border-red-100 text-red-700 flex items-center justify-between text-xs">
          <div className="flex items-center gap-1.5">
            <AlertCircle className="w-3.5 h-3.5 text-red-500 shrink-0" />
            <span className="text-[11px]">{apiError}</span>
          </div>
          {onRefresh && (
            <button
              type="button"
              onClick={onRefresh}
              className="px-2 py-0.5 bg-red-100 hover:bg-red-200 text-red-800 font-semibold rounded text-[10px] transition-colors"
            >
              Retry
            </button>
          )}
        </div>
      )}

      {/* ------------------------------------------------------------------ */}
      {/* 3. Calendar Grid & Body (Collapsible on mobile)                     */}
      {/* ------------------------------------------------------------------ */}
      <div className={`${isMobileCollapsed ? "hidden lg:block" : "block"} transition-all`}>
        {/* Loading Skeleton */}
        {loading ? (
          <div className="p-3 space-y-1.5 animate-pulse">
            <div className="grid grid-cols-7 gap-1">
              {Array.from({ length: 7 }).map((_, i) => (
                <div key={`skeleton-header-${i}`} className="h-5 bg-slate-100 rounded" />
              ))}
            </div>
            <div className="grid grid-cols-7 gap-1">
              {Array.from({ length: 35 }).map((_, i) => (
                <div key={`skeleton-cell-${i}`} className="h-10 bg-slate-100 rounded-lg" />
              ))}
            </div>
          </div>
        ) : (
          <div className="p-2.5 sm:p-3">
            {/* Weekday Names Header */}
            <div className="grid grid-cols-7 gap-1 mb-1 text-center">
              {WEEKDAY_NAMES.map((name, i) => {
                const isWeeklyHolidayCol = weeklyHolidaySet.has(i);
                return (
                  <div
                    key={`weekday-${name}`}
                    className={`text-[10px] font-bold uppercase tracking-wider py-1 ${
                      isWeeklyHolidayCol ? "text-rose-600 font-extrabold" : "text-slate-600"
                    }`}
                  >
                    {name}
                  </div>
                );
              })}
            </div>

            {/* Days Grid */}
            <div className="grid grid-cols-7 gap-1">
              {calendarCells.map((cell) => {
                const isToday = cell.dateStr === todayStr;
                const isSelected = cell.dateStr === selectedDate;
                const cellSaved = savedHolidaysByDate.get(cell.dateStr) || [];
                const cellCandidates = previewCandidatesByDate.get(cell.dateStr) || [];
                const hasSaved = cellSaved.length > 0;
                const hasCandidate = cellCandidates.length > 0;
                const hasConflict = hasSaved && hasCandidate;
                const totalCount = cellSaved.length + cellCandidates.length;

                const primarySaved = cellSaved[0];
                const primaryCandidate = cellCandidates[0];
                const holidayName = primarySaved?.holidayName || primaryCandidate?.name || "";
                const isPoya = holidayName.toLowerCase().includes("poya");

                // Derive primary indicators
                const hasHalfDay = cellSaved.some((h) => h.isHalfDay);
                const hasRecurring = cellSaved.some((h) => h.isRecurring);

                return (
                  <div
                    key={cell.dateStr}
                    className="relative group"
                    onMouseEnter={(e) => {
                      if (hasSaved || hasCandidate) {
                        const rect = e.currentTarget.getBoundingClientRect();
                        setHoveredDate(cell.dateStr);
                        setHoverPosition({ x: rect.left, y: rect.bottom + 4 });
                      }
                    }}
                    onMouseLeave={() => setHoveredDate(null)}
                  >
                    <button
                      type="button"
                      onClick={() => {
                        onSelectDate(isSelected ? null : cell.dateStr);
                        if (hasCandidate && onLocatePreviewItem && activeTab === "cbsl") {
                          onLocatePreviewItem(cell.dateStr);
                        }
                      }}
                      className={`w-full min-h-[42px] p-1 rounded-xl flex flex-col items-center justify-between transition-all text-xs focus:outline-none focus:ring-2 focus:ring-blue-400 ${
                        !cell.isCurrentMonth
                          ? "opacity-30 text-slate-400 hover:opacity-60 bg-slate-50/40"
                          : isSelected
                          ? "bg-blue-600 text-white font-bold shadow-xs shadow-blue-500/20"
                          : hasConflict
                          ? "bg-amber-50/90 hover:bg-amber-100/90 border-2 border-dashed border-amber-400 text-amber-950 font-bold"
                          : hasCandidate
                          ? "bg-blue-50/50 hover:bg-blue-100/60 border-2 border-dashed border-blue-400 text-blue-900"
                          : hasSaved
                          ? "bg-blue-50/60 hover:bg-blue-100/70 border border-blue-200/80 text-slate-900"
                          : cell.isWeekend
                          ? "bg-slate-50/60 hover:bg-slate-100 text-slate-500"
                          : "hover:bg-slate-100 text-slate-700"
                      } ${isToday && !isSelected ? "ring-2 ring-blue-500 font-bold bg-blue-50/30" : ""}`}
                      aria-label={`${cell.dateStr}${
                        hasSaved ? ` - Saved: ${cellSaved.map((h) => h.holidayName).join(", ")}` : ""
                      }${hasCandidate ? ` - Candidate: ${cellCandidates.map((c) => c.name).join(", ")}` : ""}`}
                      aria-pressed={isSelected}
                    >
                      {/* Top: Day Number and Micro Badges */}
                      <div className="w-full flex items-center justify-between px-0.5">
                        <span
                          className={`text-[10px] leading-tight ${
                            isSelected
                              ? "text-white font-bold"
                              : isToday
                              ? "text-blue-600 font-bold"
                              : hasConflict
                              ? "text-amber-700 font-bold"
                              : hasSaved || hasCandidate
                              ? "text-rose-600 font-extrabold"
                              : cell.isCurrentMonth
                              ? cell.isWeekend
                                ? "text-slate-400 font-medium"
                                : "text-slate-800 font-medium"
                              : "text-slate-300"
                          }`}
                        >
                          {cell.dayNumber}
                        </span>

                        {/* Top-right micro icons */}
                        <div className="flex items-center gap-0.5">
                          {hasConflict && (
                            <span title="Date conflict between saved holiday and preview candidate">
                              <AlertTriangle
                                className={`w-2.5 h-2.5 ${isSelected ? "text-amber-200" : "text-amber-600"}`}
                                aria-hidden="true"
                              />
                            </span>
                          )}
                          {!hasConflict && hasCandidate && (
                            <span title="Candidate holiday preview">
                              <Sparkles
                                className={`w-2.5 h-2.5 ${isSelected ? "text-blue-200" : "text-blue-600"}`}
                                aria-hidden="true"
                              />
                            </span>
                          )}
                          {hasRecurring && (
                            <span title="Annual recurring holiday">
                              <Repeat
                                className={`w-2.5 h-2.5 ${isSelected ? "text-blue-100" : "text-indigo-500"}`}
                                aria-hidden="true"
                              />
                            </span>
                          )}
                          {hasHalfDay && (
                            <span title="Half-day holiday">
                              <Clock
                                className={`w-2.5 h-2.5 ${isSelected ? "text-amber-200" : "text-amber-600"}`}
                                aria-hidden="true"
                              />
                            </span>
                          )}
                        </div>
                      </div>

                      {/* Bottom: Explicit Holiday Name / Poya Day Mention */}
                      {totalCount > 0 ? (
                        <div className="w-full mt-0.5 flex flex-col items-center">
                          {isPoya ? (
                            <span
                              className={`w-full text-center px-0.5 py-0.2 rounded text-[7.5px] font-bold leading-tight truncate ${
                                isSelected
                                  ? "bg-white/20 text-white"
                                  : hasConflict
                                  ? "bg-amber-100 text-amber-900 border border-amber-300"
                                  : "bg-amber-100/90 text-amber-900 border border-amber-300/80 shadow-2xs"
                              }`}
                              title={holidayName}
                            >
                              🌕 Poya
                            </span>
                          ) : totalCount === 1 ? (
                            <span
                              className={`w-full text-center px-0.5 py-0.2 rounded text-[7.5px] font-semibold leading-tight truncate ${
                                isSelected
                                  ? "bg-white/20 text-white"
                                  : hasConflict
                                  ? "bg-amber-100 text-amber-800 border border-amber-300"
                                  : hasCandidate && !hasSaved
                                  ? "bg-blue-50 text-blue-800 border border-dashed border-blue-300"
                                  : "bg-rose-50 text-rose-700 border border-rose-200"
                              }`}
                              title={holidayName}
                            >
                              {holidayName.split(" ")[0]}
                            </span>
                          ) : (
                            <span
                              className={`px-1.5 py-0.2 rounded-full text-[8px] font-extrabold leading-tight ${
                                isSelected
                                  ? "bg-white text-blue-700"
                                  : hasConflict
                                  ? "bg-amber-600 text-white"
                                  : "bg-blue-600 text-white shadow-2xs"
                              }`}
                              title={`${totalCount} events: ${cellSaved.map(h => h.holidayName).concat(cellCandidates.map(c => c.name)).join(", ")}`}
                            >
                              +{totalCount}
                            </span>
                          )}
                        </div>
                      ) : (
                        <div className="h-3" />
                      )}
                    </button>
                  </div>
                );
              })}
            </div>
          </div>
        )}

        {/* ---------------------------------------------------------------- */}
        {/* 4. Accessible Legend (Expandable)                                 */}
        {/* ---------------------------------------------------------------- */}
        <div className="px-3 pb-2.5 border-t border-slate-100 pt-2.5">
          <button
            type="button"
            onClick={() => setIsLegendExpanded((prev) => !prev)}
            className="w-full flex items-center justify-between text-[10px] font-semibold text-slate-500 hover:text-slate-800 transition-colors"
            aria-expanded={isLegendExpanded}
          >
            <div className="flex items-center gap-1.5">
              <Info className="w-3.5 h-3.5 text-slate-400" />
              <span>Calendar Legend & Key</span>
            </div>
            {isLegendExpanded ? <ChevronUp className="w-3.5 h-3.5" /> : <ChevronDown className="w-3.5 h-3.5" />}
          </button>

          {isLegendExpanded && (
            <div className="grid grid-cols-2 gap-y-1 gap-x-2 pt-2 text-[9px] text-slate-600 border-t border-slate-100 mt-2 animate-fade-in">
              <div className="flex items-center gap-1.5">
                <span className="w-2 h-2 rounded-full bg-blue-500 shrink-0" />
                <span className="font-medium">CBSL Official</span>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="w-2 h-2 rounded-full bg-amber-500 shrink-0" />
                <span className="font-medium">Induwara Fallback</span>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="w-2 h-2 rounded-full bg-purple-500 shrink-0" />
                <span className="font-medium">CSV/JSON Import</span>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="w-2 h-2 rounded-full bg-emerald-500 shrink-0" />
                <span className="font-medium">Manual / Custom</span>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="w-2 h-2 rounded-full border border-dashed border-blue-600 bg-blue-100 shrink-0" />
                <span className="font-medium">Preview Candidate</span>
              </div>
              <div className="flex items-center gap-1.5">
                <AlertTriangle className="w-2.5 h-2.5 text-amber-600 shrink-0" />
                <span className="font-medium">Date Conflict</span>
              </div>
              <div className="flex items-center gap-1.5">
                <Clock className="w-2.5 h-2.5 text-amber-600 shrink-0" />
                <span className="font-medium">Half-Day (0.5d)</span>
              </div>
              <div className="flex items-center gap-1.5">
                <Repeat className="w-2.5 h-2.5 text-indigo-600 shrink-0" />
                <span className="font-medium">Annual Recurring</span>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="w-2 h-2 rounded-full bg-slate-400 shrink-0" />
                <span className="font-medium">Inactive Holiday</span>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="px-1 py-0.2 rounded-full text-[8px] font-bold bg-blue-600 text-white shrink-0">
                  2+
                </span>
                <span className="font-medium">Multiple on Date</span>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="w-2 h-2 rounded-full ring-2 ring-blue-500 bg-white shrink-0" />
                <span className="font-medium">Today</span>
              </div>
              <div className="flex items-center gap-1.5">
                <span className="w-2 h-2 rounded bg-blue-600 shrink-0" />
                <span className="font-medium">Selected Date</span>
              </div>
            </div>
          )}
        </div>

        {/* ---------------------------------------------------------------- */}
        {/* 5. Selected Date Details Card                                     */}
        {/* ---------------------------------------------------------------- */}
        {selectedDate && (
          <div className="p-3 bg-slate-50/90 border-t border-slate-200 animate-fade-in space-y-2.5">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-1.5">
                <CalendarDays className="w-3.5 h-3.5 text-blue-600" />
                <span className="text-[11px] font-bold text-slate-900">{formatLongDate(selectedDate)}</span>
              </div>
              <button
                type="button"
                onClick={() => onSelectDate(null)}
                className="text-slate-400 hover:text-slate-600 p-0.5 rounded hover:bg-slate-200 transition-colors"
                title="Clear date selection"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            </div>

            {/* In CBSL tab with Candidate Preview Items */}
            {activeTab === "cbsl" && selectedDateCandidates.length > 0 && (
              <div className="space-y-1.5">
                <div className="flex items-center gap-1 text-[10px] font-bold text-blue-800">
                  <Sparkles className="w-3 h-3 text-blue-600" />
                  <span>Preview Candidates ({selectedDateCandidates.length}):</span>
                </div>
                {selectedDateCandidates.map((c, idx) => (
                  <div
                    key={`cand-${c.date}-${c.name}-${c.sourceType}-${idx}`}
                    className="p-2 bg-blue-50/70 rounded-xl border border-dashed border-blue-300 text-xs space-y-1.5"
                  >
                    <div className="flex items-start justify-between gap-1.5">
                      <div>
                        <div className="flex items-center gap-1 flex-wrap">
                          <span className="font-bold text-slate-900 text-[11px]">{c.name}</span>
                          <span className="px-1 py-0.2 rounded text-[8px] font-bold bg-amber-100 text-amber-800 border border-amber-300 border-dashed">
                            Preview
                          </span>
                          <span className="px-1 py-0.2 rounded text-[8px] font-bold bg-blue-100 text-blue-800">
                            {c.sourceType}
                          </span>
                        </div>
                        <div className="flex items-center gap-1 text-[9px] text-slate-600 mt-0.5">
                          <span>Status: <strong>{c.status}</strong></span>
                          {c.action && <span>• Action: <strong>{c.action}</strong></span>}
                        </div>
                      </div>

                      {onLocatePreviewItem && (
                        <button
                          type="button"
                          onClick={() => onLocatePreviewItem(selectedDate)}
                          className="inline-flex items-center gap-1 px-2 py-0.5 text-[9px] font-semibold text-blue-700 bg-white hover:bg-blue-100 border border-blue-200 rounded shadow-2xs transition-colors shrink-0"
                          title="Locate candidate in preview table"
                        >
                          <span>Locate</span>
                          <ArrowRight className="w-2.5 h-2.5" />
                        </button>
                      )}
                    </div>
                  </div>
                ))}
              </div>
            )}

            {/* Saved Operational Holidays on Date */}
            {selectedDateSaved.length > 0 && (
              <div className="space-y-1.5">
                <p className="text-[10px] font-bold text-slate-700">
                  {selectedDateSaved.length} {selectedDateSaved.length === 1 ? "Saved Operational Holiday" : "Saved Operational Holidays"}:
                </p>

                {selectedDateSaved.map((h, i) => (
                  <div
                    key={`cal-holiday-${h.holidayID ?? i}-${i}`}
                    className="p-2.5 bg-white rounded-xl border border-slate-200 shadow-2xs space-y-1.5"
                  >
                    <div className="flex items-start justify-between gap-1.5">
                      <div>
                        <div className="flex items-center gap-1 flex-wrap">
                          <h4 className="text-[11px] font-bold text-slate-900">{h.holidayName}</h4>
                          {h.sourceType === "CBSL" ? (
                            <span className="inline-flex items-center gap-0.5 px-1 py-0.2 rounded text-[8px] font-bold bg-blue-50 text-blue-700 border border-blue-200">
                              <DownloadCloud className="w-2.5 h-2.5" /> CBSL
                            </span>
                          ) : h.sourceType === "INDUWARA" ? (
                            <span className="inline-flex items-center gap-0.5 px-1 py-0.2 rounded text-[8px] font-bold bg-amber-50 text-amber-800 border border-amber-200">
                              <Globe className="w-2.5 h-2.5" /> Induwara
                            </span>
                          ) : h.sourceType === "CSV" || h.sourceType === "JSON" ? (
                            <span className="inline-flex items-center gap-0.5 px-1 py-0.2 rounded text-[8px] font-bold bg-purple-50 text-purple-700 border border-purple-200">
                              <FileSpreadsheet className="w-2.5 h-2.5" /> {h.sourceType}
                            </span>
                          ) : (
                            <span className="inline-flex items-center gap-0.5 px-1 py-0.2 rounded text-[8px] font-bold bg-slate-100 text-slate-600 border border-slate-200">
                              <User className="w-2.5 h-2.5" /> Manual
                            </span>
                          )}

                          {h.isManuallyModified && (
                            <span className="px-1 py-0.2 rounded text-[8px] font-bold bg-amber-50 text-amber-700 border border-amber-200">
                              Customized
                            </span>
                          )}
                        </div>

                        <div className="flex items-center gap-1 mt-1 flex-wrap">
                          <span className="px-1 py-0.2 rounded text-[8px] font-semibold bg-slate-100 text-slate-700">
                            {h.holidayType}
                          </span>
                          {h.isBankHoliday && (
                            <span className="px-1 py-0.2 text-[8px] font-bold bg-blue-100 text-blue-800 rounded">
                              Bank
                            </span>
                          )}
                          {h.isPublicHoliday && (
                            <span className="px-1 py-0.2 text-[8px] font-bold bg-emerald-100 text-emerald-800 rounded">
                              Public
                            </span>
                          )}
                          {h.isMercantileHoliday && (
                            <span className="px-1 py-0.2 text-[8px] font-bold bg-amber-100 text-amber-800 rounded">
                              Mercantile
                            </span>
                          )}
                          {h.isHalfDay && (
                            <span className="inline-flex items-center gap-0.5 px-1 py-0.2 text-[8px] font-bold bg-amber-50 text-amber-800 border border-amber-200 rounded">
                              <Clock className="w-2.5 h-2.5" />
                              {h.halfDayPeriod === "FIRST_HALF" ? "1st Half" : "2nd Half"}
                            </span>
                          )}
                          {h.isRecurring && (
                            <span className="inline-flex items-center gap-0.5 px-1 py-0.2 text-[8px] font-bold bg-indigo-50 text-indigo-700 border border-indigo-200 rounded">
                              <Repeat className="w-2.5 h-2.5" /> Annual
                            </span>
                          )}
                          {!h.isActive && (
                            <span className="px-1 py-0.2 text-[8px] font-bold bg-slate-100 text-slate-500 rounded">
                              Inactive
                            </span>
                          )}
                        </div>
                      </div>

                      {/* Holiday Actions */}
                      <div className="flex items-center gap-1 shrink-0">
                        <button
                          type="button"
                          onClick={() => onViewHoliday(h)}
                          className="p-1 text-slate-500 hover:text-blue-600 hover:bg-blue-50 rounded transition-colors"
                          title="View holiday"
                        >
                          <Eye className="w-3.5 h-3.5" />
                        </button>
                        {canManage && (
                          <>
                            <button
                              type="button"
                              onClick={() => onEditHoliday(h)}
                              className="p-1 text-slate-500 hover:text-amber-600 hover:bg-amber-50 rounded transition-colors"
                              title="Edit holiday"
                            >
                              <Edit2 className="w-3.5 h-3.5" />
                            </button>
                            {onToggleStatus && (
                              <button
                                type="button"
                                onClick={() => onToggleStatus(h)}
                                className={`p-1 rounded transition-colors ${
                                  h.isActive
                                    ? "text-slate-500 hover:text-red-600 hover:bg-red-50"
                                    : "text-slate-500 hover:text-emerald-600 hover:bg-emerald-50"
                                }`}
                                title={h.isActive ? "Deactivate holiday" : "Activate holiday"}
                              >
                                <Power className="w-3.5 h-3.5" />
                              </button>
                            )}
                            {onDeleteHoliday && (
                              <button
                                type="button"
                                onClick={() => onDeleteHoliday(h)}
                                className="p-1 text-slate-500 hover:text-rose-600 hover:bg-rose-50 rounded transition-colors"
                                title="Delete holiday"
                              >
                                <Trash2 className="w-3.5 h-3.5" />
                              </button>
                            )}
                          </>
                        )}
                      </div>
                    </div>
                  </div>
                ))}
              </div>
            )}

            {/* No saved holidays and no candidates */}
            {selectedDateSaved.length === 0 && selectedDateCandidates.length === 0 && (
              <div className="p-3 bg-white rounded-xl border border-dashed border-slate-300 text-center space-y-1.5">
                <p className="text-[11px] text-slate-500">No holiday scheduled on this date.</p>
                {canManage && activeTab === "custom" && (
                  <button
                    type="button"
                    onClick={() => onAddHoliday(selectedDate)}
                    className="inline-flex items-center gap-1 px-2.5 py-1 bg-blue-600 hover:bg-blue-700 text-white rounded-lg text-[10px] font-semibold shadow-2xs transition-colors"
                  >
                    <Plus className="w-3 h-3" />
                    <span>Add Holiday on this Date</span>
                  </button>
                )}
              </div>
            )}
          </div>
        )}
      </div>

      {/* ------------------------------------------------------------------ */}
      {/* 6. Hover Popover Tooltip for Holiday Cell                          */}
      {/* ------------------------------------------------------------------ */}
      {hoveredDate && (hoveredSaved.length > 0 || hoveredCandidates.length > 0) && (
        <div className="hidden lg:block fixed z-50 pointer-events-none" style={{ left: hoverPosition?.x ?? 0, top: hoverPosition?.y ?? 0 }}>
          <div className="w-64 p-2.5 bg-slate-900 text-white rounded-xl shadow-xl text-xs space-y-1.5 animate-fade-in border border-slate-800">
            <div className="border-b border-slate-800 pb-1">
              <p className="font-bold text-slate-200 text-[11px]">{formatLongDate(hoveredDate)}</p>
              <div className="flex items-center gap-2 text-[9px] text-slate-400">
                {hoveredSaved.length > 0 && <span>{hoveredSaved.length} saved</span>}
                {hoveredCandidates.length > 0 && <span className="text-amber-400 font-semibold">{hoveredCandidates.length} preview candidate</span>}
              </div>
            </div>

            <div className="space-y-1.5 max-h-48 overflow-y-auto pr-1">
              {/* Saved list */}
              {hoveredSaved.map((h, i) => {
                const isPoya = h.holidayName.toLowerCase().includes("poya");
                return (
                  <div
                    key={`hover-holiday-${h.holidayID ?? i}-${i}`}
                    className="space-y-1 border-b border-slate-800/60 pb-1.5 last:border-0 last:pb-0"
                  >
                    <div className="flex items-center gap-1.5">
                      <span className={`w-2 h-2 rounded-full shrink-0 ${isPoya ? "bg-amber-400" : "bg-rose-500"}`} />
                      <p className="font-bold text-white leading-tight text-xs">
                        {isPoya && "🌕 "}{h.holidayName}
                      </p>
                    </div>

                    <div className="flex items-center gap-1 flex-wrap pl-3.5">
                      {h.isBankHoliday && (
                        <span className="px-1.5 py-0.2 rounded text-[9px] font-bold bg-blue-900/90 text-blue-200 border border-blue-700">
                          Bank
                        </span>
                      )}
                      {h.isPublicHoliday && (
                        <span className="px-1.5 py-0.2 rounded text-[9px] font-bold bg-emerald-900/90 text-emerald-200 border border-emerald-700">
                          Public
                        </span>
                      )}
                      {h.isMercantileHoliday && (
                        <span className="px-1.5 py-0.2 rounded text-[9px] font-bold bg-amber-900/90 text-amber-200 border border-amber-700">
                          Mercantile
                        </span>
                      )}
                      {h.sourceType && (
                        <span className="text-[9px] text-slate-400">
                          from {h.sourceType === "CBSL" ? "the CBSL list" : h.sourceType}
                        </span>
                      )}
                      {h.isHalfDay && (
                        <span className="px-1.5 py-0.2 rounded text-[9px] font-bold bg-amber-950 text-amber-300">
                          Half-Day
                        </span>
                      )}
                    </div>

                    <p className="text-[9px] text-slate-400 italic pl-3.5">
                      Click to view details or manage
                    </p>
                  </div>
                );
              })}

              {/* Preview candidates */}
              {hoveredCandidates.map((c, i) => (
                <div
                  key={`hover-cand-${c.date}-${c.name}-${c.sourceType}-${i}`}
                  className="space-y-0.5 border-b border-slate-800/60 pb-1 last:border-0 last:pb-0"
                >
                  <div className="flex items-center gap-1">
                    <span className="w-1.5 h-1.5 rounded-full border border-dashed border-amber-400 bg-amber-400/40 shrink-0" />
                    <p className="font-semibold text-amber-300 leading-tight text-[11px]">{c.name}</p>
                  </div>
                  <div className="flex items-center gap-1 flex-wrap text-[8px] text-slate-300 pl-2.5">
                    <span className="text-amber-400 font-bold">Preview: {c.status}</span>
                    <span>• {c.sourceType}</span>
                    <span className="text-slate-400 italic">(Not saved yet)</span>
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
