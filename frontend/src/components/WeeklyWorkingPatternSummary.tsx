"use client";
// Provides the reusable weekly working pattern summary interface used across the frontend.

import { useState } from "react";
import {
  CalendarDays,
  ChevronDown,
  ChevronUp,
  RotateCcw,
  Save,
  Check,
  CheckCircle2,
} from "lucide-react";

export interface WeeklyHolidayDay {
  dayIndex: number; // 0 = Sunday, 1 = Monday, 2 = Tuesday, 3 = Wednesday, 4 = Thursday, 5 = Friday, 6 = Saturday
  dayName: string;
  isHoliday: boolean;
}

export const DEFAULT_WEEKLY_HOLIDAYS: WeeklyHolidayDay[] = [
  { dayIndex: 1, dayName: "Monday", isHoliday: false },
  { dayIndex: 2, dayName: "Tuesday", isHoliday: false },
  { dayIndex: 3, dayName: "Wednesday", isHoliday: false },
  { dayIndex: 4, dayName: "Thursday", isHoliday: false },
  { dayIndex: 5, dayName: "Friday", isHoliday: false },
  { dayIndex: 6, dayName: "Saturday", isHoliday: false },
  { dayIndex: 0, dayName: "Sunday", isHoliday: true },
];

export const STORAGE_KEY_WEEKLY_HOLIDAYS = "gp_weekly_holidays_config";

interface WeeklyWorkingPatternProps {
  schedule?: WeeklyHolidayDay[];
  onChange?: (updated: WeeklyHolidayDay[]) => void;
  canManage?: boolean;
}

// Renders the weekly working pattern summary interface and coordinates its data and user interactions.
export default function WeeklyWorkingPatternSummary({
  schedule,
  onChange,
  canManage = true,
}: WeeklyWorkingPatternProps) {
  const [isExpanded, setIsExpanded] = useState<boolean>(true);
  const [savedDays, setSavedDays] = useState<WeeklyHolidayDay[]>(
    schedule && schedule.length === 7 ? schedule : DEFAULT_WEEKLY_HOLIDAYS
  );
  const [draftDays, setDraftDays] = useState<WeeklyHolidayDay[]>(
    schedule && schedule.length === 7 ? schedule : DEFAULT_WEEKLY_HOLIDAYS
  );
  const [showSavedFeedback, setShowSavedFeedback] = useState<boolean>(false);

  // Adjust state during render when prop schedule changes (React 19 pattern)
  const [prevSchedule, setPrevSchedule] = useState<WeeklyHolidayDay[] | undefined>(schedule);
  if (schedule !== prevSchedule) {
    setPrevSchedule(schedule);
    if (schedule && schedule.length === 7) {
      setSavedDays(schedule);
      setDraftDays(schedule);
    }
  }

  const isDirty = draftDays.some((d, idx) => d.isHoliday !== savedDays[idx].isHoliday);

  const workingDaysCount = 7 - draftDays.filter((d) => d.isHoliday).length;

  // Handles the toggle workflow.
  const handleToggle = (dayIndex: number) => {
    if (!canManage) return;
    setDraftDays((prev) =>
      prev.map((item) =>
        item.dayIndex === dayIndex ? { ...item, isHoliday: !item.isHoliday } : item
      )
    );
  };

  // Handles the undo workflow.
  const handleUndo = () => {
    setDraftDays(savedDays);
  };

  // Handles the save workflow.
  const handleSave = () => {
    setSavedDays(draftDays);
    try {
      localStorage.setItem(STORAGE_KEY_WEEKLY_HOLIDAYS, JSON.stringify(draftDays));
    } catch {
      // ignore storage errors
    }
    if (onChange) {
      onChange(draftDays);
    }
    setShowSavedFeedback(true);
    setTimeout(() => {
      setShowSavedFeedback(false);
    }, 2500);
  };

  return (
    <div className="bg-white rounded-2xl border border-slate-200 shadow-2xs overflow-hidden">
      {/* Header Bar */}
      <div className="p-3 bg-gradient-to-r from-slate-50 to-white border-b border-slate-100 flex items-center justify-between">
        <div className="flex items-center gap-2">
          <div className="w-7 h-7 rounded-lg bg-blue-50 text-blue-600 flex items-center justify-center font-bold text-xs shadow-2xs border border-blue-100/60">
            <CalendarDays className="w-3.5 h-3.5" />
          </div>
          <div>
            <h4 className="text-xs font-bold text-slate-900 leading-tight">Weekly Holidays</h4>
            <p className="text-[10px] text-slate-500 font-medium">
              {workingDaysCount} Working {workingDaysCount === 1 ? "day" : "days"} / week
            </p>
          </div>
        </div>

        <div className="flex items-center gap-1.5">
          {showSavedFeedback && (
            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-100 text-emerald-800 animate-fade-in">
              <Check className="w-3 h-3" />
              Saved
            </span>
          )}

          <button
            type="button"
            onClick={() => setIsExpanded((prev) => !prev)}
            className="p-1 text-slate-400 hover:text-slate-700 hover:bg-slate-100 rounded-md transition-colors"
            title={isExpanded ? "Collapse weekly holidays" : "Expand weekly holidays"}
            aria-expanded={isExpanded}
          >
            {isExpanded ? <ChevronUp className="w-4 h-4" /> : <ChevronDown className="w-4 h-4" />}
          </button>
        </div>
      </div>

      {/* Body List with Toggle Switches */}
      {isExpanded && (
        <div className="p-3 space-y-2 animate-fade-in text-xs">
          {draftDays.map((item) => (
            <div
              key={`pattern-day-${item.dayName}`}
              className="flex items-center justify-between py-1 px-2 rounded-xl hover:bg-slate-50/80 transition-colors"
            >
              <span className="text-[11px] font-semibold text-slate-800">
                {item.dayName}
              </span>

              <div className="flex items-center gap-2.5">
                {item.isHoliday ? (
                  <span className="text-[11px] font-bold text-rose-600">
                    Holiday
                  </span>
                ) : (
                  <span className="text-[11px] font-medium text-slate-500">
                    Working day
                  </span>
                )}

                {/* Toggle switch button */}
                <button
                  type="button"
                  role="switch"
                  aria-checked={item.isHoliday}
                  aria-label={`Toggle ${item.dayName} as holiday or working day`}
                  disabled={!canManage}
                  onClick={() => handleToggle(item.dayIndex)}
                  className={`relative inline-flex h-5 w-9 shrink-0 cursor-pointer rounded-full border-2 border-transparent transition-colors duration-200 ease-in-out focus:outline-none focus:ring-2 focus:ring-blue-500 focus:ring-offset-1 disabled:opacity-50 disabled:cursor-not-allowed ${
                    item.isHoliday ? "bg-blue-600" : "bg-slate-300"
                  }`}
                >
                  <span
                    className={`pointer-events-none inline-block h-4 w-4 transform rounded-full bg-white shadow-md ring-0 transition duration-200 ease-in-out ${
                      item.isHoliday ? "translate-x-4" : "translate-x-0"
                    }`}
                  />
                </button>
              </div>
            </div>
          ))}

          {/* Action Row: Undo / Save buttons (matches Finnect reference UI) */}
          <div className="pt-2.5 border-t border-slate-100 mt-2 flex items-center justify-between">
            <span className="text-[10px] text-slate-500 font-medium">
              {isDirty ? (
                <span className="text-amber-600 font-semibold">Unsaved changes</span>
              ) : (
                <span className="inline-flex items-center gap-1 text-slate-400">
                  <CheckCircle2 className="w-3 h-3 text-emerald-500" />
                  Schedule active
                </span>
              )}
            </span>

            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={handleUndo}
                disabled={!isDirty}
                className="flex items-center gap-1 px-2.5 py-1 text-xs font-semibold text-slate-600 hover:text-slate-900 hover:bg-slate-100 rounded-lg border border-slate-200 transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
                title="Undo changes to weekly schedule"
              >
                <RotateCcw className="w-3 h-3" />
                <span>Undo</span>
              </button>

              <button
                type="button"
                onClick={handleSave}
                disabled={!isDirty}
                className="flex items-center gap-1 px-3 py-1 text-xs font-bold text-white bg-blue-600 hover:bg-blue-700 rounded-lg shadow-2xs transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
                title="Save weekly holiday settings"
              >
                <Save className="w-3 h-3" />
                <span>Save</span>
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
