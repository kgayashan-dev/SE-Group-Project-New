"use client";
// Provides the reusable recent activity interface used across the frontend.

import { CheckCircle2, Clock, XCircle, AlertCircle } from "lucide-react";

export type ActivityItem = {
  id: number;
  action: string;
  user: string;
  time: string;
  type: "success" | "pending" | "error" | "info";
};

const iconMap = {
  success: <CheckCircle2 className="w-4 h-4 text-green-500" />,
  pending: <Clock className="w-4 h-4 text-amber-500" />,
  error:   <XCircle className="w-4 h-4 text-red-500" />,
  info:    <AlertCircle className="w-4 h-4 text-blue-500" />,
};

const dotMap = {
  success: "bg-green-500",
  pending: "bg-amber-500",
  error:   "bg-red-500",
  info:    "bg-blue-500",
};

interface RecentActivityProps {
  items: ActivityItem[];
}

// Renders the recent activity interface and coordinates its data and user interactions.
export default function RecentActivity({ items }: RecentActivityProps) {
  return (
    <div className="bg-white rounded-xl border border-gray-200 shadow-xs p-3.5 sm:p-4">
      <div className="flex items-center justify-between mb-2.5">
        <h3 className="text-xs font-bold text-gray-800 uppercase tracking-wider">Recent Activity</h3>
        <span className="text-[11px] text-gray-400 font-medium">{items.length} entries</span>
      </div>

      <div className="space-y-0">
        {items.map((item, idx) => (
          <div
            key={`activity-${item.id ?? idx}-${idx}`}
            className="flex gap-2.5 py-2 border-b border-gray-50 last:border-0"
          >
            {/* Timeline dot */}
            <div className="flex flex-col items-center">
              <div className={`w-1.5 h-1.5 rounded-full mt-1.5 ${dotMap[item.type]}`} />
              {idx < items.length - 1 && (
                <div className="w-px flex-1 bg-gray-100 mt-1" />
              )}
            </div>

            {/* Content */}
            <div className="flex-1 min-w-0">
              <div className="flex items-center gap-1.5 mb-0.5">
                {iconMap[item.type]}
                <p className="text-xs text-gray-800 font-medium truncate">{item.action}</p>
              </div>
              <div className="flex items-center justify-between text-[11px]">
                <p className="text-gray-400 font-mono">{item.user}</p>
                <p className="text-gray-400">{item.time}</p>
              </div>
            </div>
          </div>
        ))}

        {items.length === 0 && (
          <p className="text-xs text-gray-400 text-center py-4">No recent activity</p>
        )}
      </div>
    </div>
  );
}
