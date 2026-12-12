"use client";
// Provides the reusable smart select interface used across the frontend.

import React from "react";
import { SearchableSelect } from "./SearchableSelect";
import { StandardSelect } from "./StandardSelect";
import { SmartSelectProps } from "./types";

/**
 * SmartSelect evaluates option count:
 * - When options.length <= 10, renders StandardSelect (shadcn/Radix select)
 * - When options.length > 10, renders SearchableSelect (shadcn/Radix combobox with cmdk)
 * - Overridden via `mode="standard" | "searchable" | "auto"`
 */
export function SmartSelect({
  mode = "auto",
  options,
  ...rest
}: SmartSelectProps) {
  const isSearchable =
    mode === "searchable" ? true : mode === "standard" ? false : options.length > 50;

  if (isSearchable) {
    return <SearchableSelect options={options} {...rest} />;
  }

  return <StandardSelect options={options} {...rest} />;
}
