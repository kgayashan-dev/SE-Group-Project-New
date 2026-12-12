"use client";
// Provides the reusable system modules interface used across the frontend.

export type SystemModule = {
  name: string;
  description: string;
  status: "active" | "inactive" | "pending";
  icon: React.ReactNode;
  href?: string;
};

const statusConfig = {
  active:   { label: "Active",   dot: "bg-green-500", badge: "bg-green-50 text-green-700 border-green-200" },
  inactive: { label: "Inactive", dot: "bg-gray-300",  badge: "bg-gray-50 text-gray-500 border-gray-200" },
  pending:  { label: "Pending",  dot: "bg-amber-400", badge: "bg-amber-50 text-amber-700 border-amber-200" },
};

interface SystemModulesProps {
  modules: SystemModule[];
}

// Renders the system modules interface and coordinates its data and user interactions.
export default function SystemModules({ modules }: SystemModulesProps) {
  return (
    <div className="bg-white rounded-xl border border-gray-200 shadow-xs p-3.5 sm:p-4">
      <div className="flex items-center justify-between mb-2.5">
        <h3 className="text-xs font-bold text-gray-800 uppercase tracking-wider">System Modules</h3>
        <span className="text-[11px] text-blue-600 font-semibold">
          {modules.filter((m) => m.status === "active").length} / {modules.length} active
        </span>
      </div>

      <div className="space-y-1.5">
        {modules.map((mod) => {
          const cfg = statusConfig[mod.status];
          return (
            <div
              key={`module-${mod.name}`}
              className="flex items-center gap-2.5 p-2 rounded-lg border border-gray-100 hover:border-blue-100 hover:bg-blue-50/30 transition-all group"
            >
              <div className="w-8 h-8 rounded-lg bg-gray-100 flex items-center justify-center text-gray-500 group-hover:bg-blue-100 group-hover:text-blue-600 transition-colors shrink-0">
                {mod.icon}
              </div>
              <div className="flex-1 min-w-0">
                <p className="text-xs font-semibold text-gray-800">{mod.name}</p>
                <p className="text-[11px] text-gray-400 truncate">{mod.description}</p>
              </div>
              <span className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold border ${cfg.badge}`}>
                <span className={`w-1.5 h-1.5 rounded-full ${cfg.dot}`} />
                {cfg.label}
              </span>
            </div>
          );
        })}
      </div>
    </div>
  );
}
