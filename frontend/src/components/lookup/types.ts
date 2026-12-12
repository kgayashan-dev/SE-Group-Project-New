// Provides the reusable types interface used across the frontend.
import React from "react";

export type LookupColumn<T> = {
  key: keyof T | string;
  label: string;
  render?: (record: T) => React.ReactNode;
  className?: string;
  headerClassName?: string;
};

export type LookupSearchRequest = {
  search: string;
  pageNumber: number;
  pageSize: number;
  activeOnly?: boolean;
};

export type LookupSearchResult<T> = {
  items: T[];
  pageNumber: number;
  pageSize: number;
  totalRecords: number;
  totalPages: number;
};

export type LookupModalProps<T> = {
  isOpen: boolean;
  title: string;
  columns: LookupColumn<T>[];
  rowKey: ((record: T) => string | number) | keyof T;
  loadRecords: (request: LookupSearchRequest) => Promise<LookupSearchResult<T>>;
  onSelect: (record: T) => void;
  onClose: () => void;
  searchPlaceholder?: string;
  emptyMessage?: string;
  pageSize?: number;
  activeOnly?: boolean;
  triggerRef?: React.RefObject<HTMLButtonElement | null>;
};

export type SearchSelectLookupProps<T> = {
  label: string;
  placeholder?: string;
  selectedValue?: T | null;
  selectedDisplayText?: string;
  selectedSecondaryText?: string;
  columns: LookupColumn<T>[];
  rowKey: ((record: T) => string | number) | keyof T;
  loadRecords: (request: LookupSearchRequest) => Promise<LookupSearchResult<T>>;
  onSelect: (record: T) => void;
  onClear?: () => void;
  disabled?: boolean;
  required?: boolean;
  error?: string;
  searchPlaceholder?: string;
  emptyMessage?: string;
  modalTitle?: string;
  ariaLabel?: string;
  className?: string;
  pageSize?: number;
  activeOnly?: boolean;
};

export type EmployeeLookupItem = {
  employeeID: number;
  employeeNumber: string;
  employeeName: string;
  firstName?: string;
  lastName?: string;
  email?: string;
  departmentID?: number | null;
  departmentName?: string;
  designationID?: number | null;
  designationName?: string;
  employmentStatus?: string;
  isActive: boolean;
};
