// Provides the reusable types interface used across the frontend.
import React from "react";

export interface SearchableSelectOption {
  value: string;
  label: string;
  description?: string;
  keywords?: string[];
  disabled?: boolean;
}

export interface SearchableSelectProps {
  options: SearchableSelectOption[];
  value?: string | null;
  onValueChange: (value: string | null) => void;
  placeholder?: string;
  searchPlaceholder?: string;
  emptyMessage?: string;
  disabled?: boolean;
  loading?: boolean;
  clearable?: boolean;
  required?: boolean;
  className?: string;
  contentClassName?: string;
  name?: string;
  id?: string;
  ariaLabel?: string;
  modal?: boolean;
}

export interface SmartSelectProps extends SearchableSelectProps {
  mode?: "auto" | "standard" | "searchable";
}

export interface LookupPage<T> {
  items: T[];
  pageNumber: number;
  pageSize: number;
  totalRecords: number;
  totalPages: number;
}

export interface RemoteLookupProps<T> {
  value?: T | null;
  onSelect: (item: T | null) => void;
  fetchItems: (
    searchTerm: string,
    pageNumber: number,
    pageSize: number,
    signal?: AbortSignal
  ) => Promise<LookupPage<T>>;
  getItemValue: (item: T) => string | number;
  getItemLabel: (item: T) => string;
  renderItem?: (item: T) => React.ReactNode;
  placeholder?: string;
  searchPlaceholder?: string;
  minimumSearchLength?: number;
  pageSize?: number;
  disabled?: boolean;
  clearable?: boolean;
  className?: string;
  modalTitle?: string;
  ariaLabel?: string;
  emptyMessage?: string;
  error?: string;
  required?: boolean;
  label?: string;
}
