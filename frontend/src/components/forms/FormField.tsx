"use client";
// Provides the reusable form field interface used across the frontend.

import React from "react";
import { cn } from "@/lib/utils";

export interface FormFieldProps {
  label?: string;
  htmlFor?: string;
  required?: boolean;
  description?: string;
  error?: string;
  children: React.ReactNode;
  className?: string;
}

// Renders the form field interface and coordinates its data and user interactions.
export function FormField({
  label,
  htmlFor,
  required = false,
  description,
  error,
  children,
  className,
}: FormFieldProps) {
  return (
    <div className={cn("flex flex-col gap-1 w-full", className)}>
      {label && (
        <label
          htmlFor={htmlFor}
          className="text-xs font-semibold text-slate-700 flex items-center gap-1 select-none"
        >
          <span>{label}</span>
          {required && <span className="text-rose-500 font-bold">*</span>}
        </label>
      )}

      {children}

      {description && !error && (
        <span className="text-[11px] text-slate-500 leading-tight">
          {description}
        </span>
      )}

      {error && (
        <span className="text-[11px] font-medium text-rose-600 leading-tight" role="alert">
          {error}
        </span>
      )}
    </div>
  );
}

export default FormField;
