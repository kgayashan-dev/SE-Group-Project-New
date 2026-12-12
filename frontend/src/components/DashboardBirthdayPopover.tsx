"use client";

import { useEffect, useRef, useState } from "react";
import { Cake, PartyPopper, X } from "lucide-react";
import type { DashboardUpcomingBirthday } from "@/utils/dashboard";

type Props = {
  birthdays: DashboardUpcomingBirthday[];
  loading: boolean;
};

const months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

function initials(name: string) {
  return name.split(/\s+/).filter(Boolean).slice(0, 2).map((part) => part[0]?.toUpperCase() ?? "").join("") || "E";
}

export default function DashboardBirthdayPopover({ birthdays, loading }: Props) {
  const [open, setOpen] = useState(false);
  const [top, setTop] = useState(72);
  const containerRef = useRef<HTMLDivElement>(null);
  const todayCount = birthdays.filter((birthday) => birthday.isToday).length;

  useEffect(() => {
    if (!open) return;
    const onOutsideClick = (event: PointerEvent) => {
      if (!containerRef.current?.contains(event.target as Node)) setOpen(false);
    };
    const onEscape = (event: KeyboardEvent) => {
      if (event.key === "Escape") setOpen(false);
    };
    document.addEventListener("pointerdown", onOutsideClick);
    document.addEventListener("keydown", onEscape);
    return () => {
      document.removeEventListener("pointerdown", onOutsideClick);
      document.removeEventListener("keydown", onEscape);
    };
  }, [open]);

  return (
    <div ref={containerRef} className="relative shrink-0">
      <button
        type="button"
        aria-label="Upcoming birthdays"
        aria-expanded={open}
        aria-controls="dashboard-birthdays-panel"
        title="Upcoming birthdays"
        onClick={(event) => {
          setTop(Math.max(8, Math.min(event.currentTarget.getBoundingClientRect().bottom + 8, window.innerHeight - 120)));
          setOpen((current) => !current);
        }}
        className="relative flex h-7 w-7 items-center justify-center rounded-md border border-slate-700 bg-slate-800 text-rose-300 transition-colors hover:border-rose-400 hover:bg-slate-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-rose-400"
      >
        <Cake className="h-4 w-4" aria-hidden="true" />
        {todayCount > 0 && <span className="absolute -right-0.5 -top-0.5 h-2 w-2 rounded-full bg-rose-400 ring-2 ring-slate-800" />}
      </button>

      <div
        id="dashboard-birthdays-panel"
        aria-hidden={!open}
        style={{ top, maxHeight: `calc(100dvh - ${top + 12}px)` }}
        className={`fixed right-0 z-50 w-[min(23rem,calc(100vw-0.5rem))] overflow-y-auto rounded-l-xl border border-r-0 border-slate-200 bg-white text-slate-800 shadow-xl custom-scrollbar transition-all duration-200 ease-out motion-reduce:transition-none ${
          open ? "visible translate-x-0 opacity-100" : "invisible pointer-events-none translate-x-3 opacity-0"
        }`}
      >
        <div className="sticky top-0 z-10 flex items-start justify-between gap-3 border-b border-slate-100 bg-white p-3.5">
          <div className="min-w-0">
            <h2 className="flex items-center gap-2 text-sm font-bold text-slate-800">
              <Cake className="h-4 w-4 text-rose-500" aria-hidden="true" />
              Upcoming birthdays
            </h2>
            <p className="mt-0.5 text-[11px] text-slate-500">Next 30 days · age they will turn</p>
          </div>
          <button type="button" onClick={() => setOpen(false)} aria-label="Close birthdays" className="rounded-md p-1 text-slate-400 hover:bg-slate-100 hover:text-slate-700">
            <X className="h-4 w-4" aria-hidden="true" />
          </button>
        </div>

        <div className="p-3">
          {todayCount > 0 && (
            <div className="mb-2 flex items-center gap-1.5 rounded-lg bg-rose-50 px-2.5 py-2 text-xs font-semibold text-rose-700">
              <PartyPopper className="h-4 w-4" aria-hidden="true" />
              {todayCount} {todayCount === 1 ? "birthday" : "birthdays"} today
            </div>
          )}
          {loading ? (
            <p className="py-6 text-center text-xs text-slate-500">Loading birthdays...</p>
          ) : birthdays.length === 0 ? (
            <p className="py-6 text-center text-xs text-slate-500">No birthdays in the next 30 days.</p>
          ) : (
            <ul className="space-y-1.5">
              {birthdays.map((birthday, index) => {
                const countdown = birthday.isToday ? "Today" : birthday.daysUntilBirthday === 1 ? "Tomorrow" : `In ${birthday.daysUntilBirthday} days`;
                return (
                  <li key={`${birthday.employeeNumber ?? birthday.displayName}-${index}`} className={`flex items-center justify-between gap-2 rounded-lg border p-2 ${birthday.isToday ? "border-rose-200 bg-rose-50" : "border-slate-100 bg-slate-50"}`}>
                    <div className="flex min-w-0 items-center gap-2.5">
                      <span className={`flex h-8 w-8 shrink-0 items-center justify-center rounded-full text-[11px] font-bold ${birthday.isToday ? "bg-rose-600 text-white" : "bg-indigo-100 text-indigo-700"}`}>
                        {initials(birthday.displayName)}
                      </span>
                      <div className="min-w-0">
                        <p className="truncate text-xs font-semibold text-slate-800">{birthday.displayName}{birthday.isCurrentUser ? " (You)" : ""}</p>
                        <p className="truncate text-[11px] text-slate-500">{[birthday.designationName, birthday.departmentName].filter(Boolean).join(" · ") || "Employee"}</p>
                        {birthday.turningAge != null && birthday.turningAge > 0 && (
                          <p className="text-[10px] font-medium text-rose-700">Turning {birthday.turningAge}</p>
                        )}
                      </div>
                    </div>
                    <div className="shrink-0 text-right">
                      <p className={`text-[10px] font-semibold ${birthday.isToday ? "text-rose-700" : "text-slate-600"}`}>{countdown}</p>
                      <p className="text-[10px] text-slate-400">{months[birthday.birthdayMonth - 1]} {birthday.birthdayDay}</p>
                    </div>
                  </li>
                );
              })}
            </ul>
          )}
        </div>
      </div>
    </div>
  );
}
