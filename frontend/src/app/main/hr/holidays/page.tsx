"use client";
import { formatDisplayDate, formatDisplayDateTime } from "@/utils/datetime";
// Renders the holidays page and coordinates its data-loading and user actions.

import { useEffect, useState, useMemo, useCallback, Suspense, useRef } from "react";
import { useSearchParams, useRouter } from "next/navigation";
import {
  CalendarDays,
  Plus,
  Search,
  Edit2,
  AlertCircle,
  X,
  RefreshCw,
  Power,
  Clock,
  Repeat,
  Info,
  DownloadCloud,
  Check,
  History,
  AlertTriangle,
  ChevronLeft,
  ChevronRight,
  FileSpreadsheet,
  FileCode,
  FileUp,
  Eye,
  Globe,
  ArrowRight,
  ExternalLink,
} from "lucide-react";
import { getApiBaseUrl } from "@/app/login/action";
import AuthGuardAccess from "@/components/AuthGuardAccess";
import { ACCESS_ID } from "@/utils/access";
import DarkPageHeader from "@/components/DarkPageHeader";
import PageShell from "@/components/layout/PageShell";
import { useAppToast } from "@/Contexts/ToastContext";
import HolidayCalendar, { CalendarPreviewCandidate } from "@/components/HolidayCalendar";
import WeeklyWorkingPatternSummary, {
  DEFAULT_WEEKLY_HOLIDAYS,
  STORAGE_KEY_WEEKLY_HOLIDAYS,
  WeeklyHolidayDay,
} from "@/components/WeeklyWorkingPatternSummary";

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

export interface HolidayFormData {
  action: "I" | "U";
  holidayId: number | null;
  holidayCode: string;
  holidayName: string;
  holidayDate: string;
  holidayType: string;
  description: string;
  isHalfDay: boolean;
  halfDayPeriod: string;
  isRecurring: boolean;
  applicableYear: number | null;
  isActive: boolean;
  isBankHoliday: boolean;
  isPublicHoliday: boolean;
  isMercantileHoliday: boolean;
}

export interface HolidaySourceAttempt {
  source: string;
  url: string;
  success: boolean;
  statusCode?: number | null;
  message?: string | null;
}

export interface OnlineHolidayItem {
  holidayDate: string;
  dayName: string;
  holidayName: string;
  isBankHoliday: boolean;
  isPublicHoliday: boolean;
  isMercantileHoliday: boolean;
  sourceType: string;
  externalKey: string;
  status: "NEW" | "EXACT_MATCH" | "UPDATE_AVAILABLE" | "MANUAL_CONFLICT" | "DATE_CONFLICT" | "MERGE_REQUIRED" | "WEEKEND_INFORMATIONAL" | "INVALID";
  statusReason?: string | null;
  canImport: boolean;
  isWeekend: boolean;
  matchedHolidayId?: number | null;
  existingHolidayName?: string | null;
  existingHolidayType?: string | null;
  existingIsManuallyModified?: boolean | null;
}

export interface HolidayImportPreviewItem {
  itemId: number;
  batchId: number;
  rawDate: string | null;
  normalizedDate: string | null;
  rawHolidayName: string;
  normalizedHolidayName: string;
  rawClassification: string | null;
  isBankHoliday: boolean;
  isPublicHoliday: boolean;
  isMercantileHoliday: boolean;
  dayOfWeekName: string | null;
  isWeekend: boolean;
  externalKey: string | null;
  itemStatus: "NEW" | "EXACT_MATCH" | "UPDATE_AVAILABLE" | "MANUAL_CONFLICT" | "DATE_CONFLICT" | "MERGE_REQUIRED" | "WEEKEND_INFORMATIONAL" | "INVALID";
  statusReason: string | null;
  matchedHolidayId: number | null;
  selectedAction: "IMPORT" | "SKIP" | "OVERWRITE" | "MERGE";
  isSelected: boolean;
  executionResult: string | null;
  errorMessage: string | null;
  existingHolidayName: string | null;
  existingHolidayType: string | null;
  existingIsBankHoliday: boolean | null;
  existingIsPublicHoliday: boolean | null;
  existingIsMercantileHoliday: boolean | null;
  existingSourceType: string | null;
  existingIsManuallyModified: boolean | null;
}

export interface HolidayImportBatchSummary {
  batchId: number;
  batchCode: string;
  sourceMode: string;
  sourceUrl: string | null;
  sourceFileName: string | null;
  sourceYear: number;
  sourceHash: string | null;
  status: string;
  totalCount: number;
  newCount: number;
  exactMatchCount: number;
  updateCount: number;
  conflictCount: number;
  mergedCount: number;
  weekendCount: number;
  invalidCount: number;
  insertedCount: number;
  updatedCount: number;
  skippedCount: number;
  executionNotes: string | null;
  createdDate: string;
  createdBy: string;
  confirmedDate: string | null;
  confirmedBy: string | null;
}

const INITIAL_FORM: HolidayFormData = {
  action: "I",
  holidayId: null,
  holidayCode: "",
  holidayName: "",
  holidayDate: "",
  holidayType: "PUBLIC",
  description: "",
  isHalfDay: false,
  halfDayPeriod: "FIRST_HALF",
  isRecurring: false,
  applicableYear: new Date().getFullYear(),
  isActive: true,
  isBankHoliday: false,
  isPublicHoliday: true,
  isMercantileHoliday: false,
};

// Converts data through normalize holiday into the expected format.
function normalizeHoliday(raw: Record<string, unknown>): Holiday {
  const rawId = raw.HolidayID ?? raw.holidayID ?? raw.HolidayId ?? raw.holidayId ?? 0;
  const isHalf = Boolean(raw.IsHalfDay ?? raw.isHalfDay ?? false);
  const isRec = Boolean(raw.IsRecurring ?? raw.isRecurring ?? false);
  const isAct = Boolean(raw.IsActive ?? raw.isActive ?? true);

  return {
    holidayID: Number(rawId),
    holidayCode: raw.HolidayCode != null ? String(raw.HolidayCode) : raw.holidayCode != null ? String(raw.holidayCode) : null,
    holidayName: String(raw.HolidayName ?? raw.holidayName ?? ""),
    holidayDate: String(raw.HolidayDate ?? raw.holidayDate ?? "").split("T")[0],
    holidayType: String(raw.HolidayType ?? raw.holidayType ?? "PUBLIC").toUpperCase(),
    description: raw.Description != null ? String(raw.Description) : raw.description != null ? String(raw.description) : null,
    isHalfDay: isHalf,
    halfDayPeriod: raw.HalfDayPeriod != null ? String(raw.HalfDayPeriod) : raw.halfDayPeriod != null ? String(raw.halfDayPeriod) : null,
    isRecurring: isRec,
    applicableYear: raw.ApplicableYear != null ? Number(raw.ApplicableYear) : raw.applicableYear != null ? Number(raw.applicableYear) : null,
    isActive: isAct,
    createdDate: raw.CreatedDate != null ? String(raw.CreatedDate) : null,
    createdBy: raw.CreatedBy != null ? String(raw.CreatedBy) : null,
    updatedDate: raw.UpdatedDate != null ? String(raw.UpdatedDate) : null,
    updatedBy: raw.UpdatedBy != null ? String(raw.UpdatedBy) : null,
    isBankHoliday: Boolean(raw.IsBankHoliday ?? raw.isBankHoliday ?? false),
    isPublicHoliday: Boolean(raw.IsPublicHoliday ?? raw.isPublicHoliday ?? false),
    isMercantileHoliday: Boolean(raw.IsMercantileHoliday ?? raw.isMercantileHoliday ?? false),
    sourceType: String(raw.SourceType ?? raw.sourceType ?? "MANUAL"),
    sourceUrl: raw.SourceUrl != null ? String(raw.SourceUrl) : raw.sourceUrl != null ? String(raw.sourceUrl) : null,
    externalKey: raw.ExternalKey != null ? String(raw.ExternalKey) : raw.externalKey != null ? String(raw.externalKey) : null,
    sourceYear: raw.SourceYear != null ? Number(raw.SourceYear) : raw.sourceYear != null ? Number(raw.sourceYear) : null,
    lastImportedDate: raw.LastImportedDate != null ? String(raw.LastImportedDate) : raw.lastImportedDate != null ? String(raw.lastImportedDate) : null,
    importBatchId: raw.ImportBatchID != null ? Number(raw.ImportBatchID) : raw.importBatchId != null ? Number(raw.importBatchId) : null,
    isManuallyModified: Boolean(raw.IsManuallyModified ?? raw.isManuallyModified ?? false),
  };
}

// Normalizes batch summary records supporting both PascalCase and camelCase properties
function normalizeBatchSummary(raw: Record<string, unknown> | null | undefined): HolidayImportBatchSummary {
  if (!raw) {
    return {
      batchId: 0,
      batchCode: "",
      sourceMode: "",
      sourceUrl: null,
      sourceFileName: null,
      sourceYear: 0,
      sourceHash: null,
      status: "",
      totalCount: 0,
      newCount: 0,
      exactMatchCount: 0,
      updateCount: 0,
      conflictCount: 0,
      mergedCount: 0,
      weekendCount: 0,
      invalidCount: 0,
      insertedCount: 0,
      updatedCount: 0,
      skippedCount: 0,
      executionNotes: null,
      createdDate: "",
      createdBy: "",
      confirmedDate: null,
      confirmedBy: null,
    };
  }

  const rawId = raw.BatchID ?? raw.batchID ?? raw.BatchId ?? raw.batchId ?? 0;
  const rawYear = raw.SourceYear ?? raw.sourceYear ?? 0;

  return {
    batchId: Number(rawId),
    batchCode: String(raw.BatchCode ?? raw.batchCode ?? ""),
    sourceMode: String(raw.SourceMode ?? raw.sourceMode ?? ""),
    sourceUrl: raw.SourceUrl != null ? String(raw.SourceUrl) : raw.sourceUrl != null ? String(raw.sourceUrl) : null,
    sourceFileName: raw.SourceFileName != null ? String(raw.SourceFileName) : raw.sourceFileName != null ? String(raw.sourceFileName) : null,
    sourceYear: Number(rawYear),
    sourceHash: raw.SourceHash != null ? String(raw.SourceHash) : raw.sourceHash != null ? String(raw.sourceHash) : null,
    status: String(raw.Status ?? raw.status ?? ""),
    totalCount: Number(raw.TotalCount ?? raw.totalCount ?? 0),
    newCount: Number(raw.NewCount ?? raw.newCount ?? 0),
    exactMatchCount: Number(raw.ExactMatchCount ?? raw.exactMatchCount ?? 0),
    updateCount: Number(raw.UpdateCount ?? raw.updateCount ?? 0),
    conflictCount: Number(raw.ConflictCount ?? raw.conflictCount ?? 0),
    mergedCount: Number(raw.MergedCount ?? raw.mergedCount ?? 0),
    weekendCount: Number(raw.WeekendCount ?? raw.weekendCount ?? 0),
    invalidCount: Number(raw.InvalidCount ?? raw.invalidCount ?? 0),
    insertedCount: Number(raw.InsertedCount ?? raw.insertedCount ?? 0),
    updatedCount: Number(raw.UpdatedCount ?? raw.updatedCount ?? 0),
    skippedCount: Number(raw.SkippedCount ?? raw.skippedCount ?? 0),
    executionNotes: raw.ExecutionNotes != null ? String(raw.ExecutionNotes) : raw.executionNotes != null ? String(raw.executionNotes) : null,
    createdDate: String(raw.CreatedDate ?? raw.createdDate ?? ""),
    createdBy: String(raw.CreatedBy ?? raw.createdBy ?? ""),
    confirmedDate: raw.ConfirmedDate != null ? String(raw.ConfirmedDate) : raw.confirmedDate != null ? String(raw.confirmedDate) : null,
    confirmedBy: raw.ConfirmedBy != null ? String(raw.ConfirmedBy) : raw.confirmedBy != null ? String(raw.confirmedBy) : null,
  };
}

// Normalizes batch items supporting both PascalCase and camelCase properties
function normalizePreviewItem(raw: Record<string, unknown> | null | undefined): HolidayImportPreviewItem {
  if (!raw) return {} as HolidayImportPreviewItem;

  const rawItemId = raw.ItemID ?? raw.itemID ?? raw.ItemId ?? raw.itemId ?? 0;
  const rawBatchId = raw.BatchID ?? raw.batchID ?? raw.BatchId ?? raw.batchId ?? 0;
  const rawMatchedId = raw.MatchedHolidayID ?? raw.matchedHolidayID ?? raw.MatchedHolidayId ?? raw.matchedHolidayId ?? null;
  const statusStr = String(raw.ItemStatus ?? raw.itemStatus ?? "NEW");

  return {
    itemId: Number(rawItemId),
    batchId: Number(rawBatchId),
    rawDate: raw.RawDate != null ? String(raw.RawDate) : raw.rawDate != null ? String(raw.rawDate) : null,
    normalizedDate: raw.NormalizedDate != null ? String(raw.NormalizedDate).split("T")[0] : raw.normalizedDate != null ? String(raw.normalizedDate).split("T")[0] : null,
    rawHolidayName: String(raw.RawHolidayName ?? raw.rawHolidayName ?? ""),
    normalizedHolidayName: String(raw.NormalizedHolidayName ?? raw.normalizedHolidayName ?? ""),
    rawClassification: raw.RawClassification != null ? String(raw.RawClassification) : raw.rawClassification != null ? String(raw.rawClassification) : null,
    isBankHoliday: Boolean(raw.IsBankHoliday ?? raw.isBankHoliday ?? false),
    isPublicHoliday: Boolean(raw.IsPublicHoliday ?? raw.isPublicHoliday ?? false),
    isMercantileHoliday: Boolean(raw.IsMercantileHoliday ?? raw.isMercantileHoliday ?? false),
    dayOfWeekName: raw.DayOfWeekName != null ? String(raw.DayOfWeekName) : raw.dayOfWeekName != null ? String(raw.dayOfWeekName) : null,
    isWeekend: Boolean(raw.IsWeekend ?? raw.isWeekend ?? false),
    externalKey: raw.ExternalKey != null ? String(raw.ExternalKey) : raw.externalKey != null ? String(raw.externalKey) : null,
    itemStatus: statusStr as HolidayImportPreviewItem["itemStatus"],
    statusReason: raw.StatusReason != null ? String(raw.StatusReason) : raw.statusReason != null ? String(raw.statusReason) : null,
    matchedHolidayId: rawMatchedId != null ? Number(rawMatchedId) : null,
    selectedAction: String(raw.SelectedAction ?? raw.selectedAction ?? "IMPORT") as HolidayImportPreviewItem["selectedAction"],
    isSelected: Boolean(raw.IsSelected ?? raw.isSelected ?? (statusStr !== "INVALID")),
    executionResult: raw.ExecutionResult != null ? String(raw.ExecutionResult) : raw.executionResult != null ? String(raw.executionResult) : null,
    errorMessage: raw.ErrorMessage != null ? String(raw.ErrorMessage) : raw.errorMessage != null ? String(raw.errorMessage) : null,
    existingHolidayName: raw.ExistingHolidayName != null ? String(raw.ExistingHolidayName) : raw.existingHolidayName != null ? String(raw.existingHolidayName) : null,
    existingHolidayType: raw.ExistingHolidayType != null ? String(raw.ExistingHolidayType) : raw.existingHolidayType != null ? String(raw.existingHolidayType) : null,
    existingIsBankHoliday: raw.ExistingIsBankHoliday != null ? Boolean(raw.ExistingIsBankHoliday) : raw.existingIsBankHoliday != null ? Boolean(raw.existingIsBankHoliday) : null,
    existingIsPublicHoliday: raw.ExistingIsPublicHoliday != null ? Boolean(raw.ExistingIsPublicHoliday) : raw.existingIsPublicHoliday != null ? Boolean(raw.existingIsPublicHoliday) : null,
    existingIsMercantileHoliday: raw.ExistingIsMercantileHoliday != null ? Boolean(raw.ExistingIsMercantileHoliday) : raw.existingIsMercantileHoliday != null ? Boolean(raw.existingIsMercantileHoliday) : null,
    existingSourceType: raw.ExistingSourceType != null ? String(raw.ExistingSourceType) : raw.existingSourceType != null ? String(raw.existingSourceType) : null,
    existingIsManuallyModified: raw.ExistingIsManuallyModified != null ? Boolean(raw.ExistingIsManuallyModified) : raw.existingIsManuallyModified != null ? Boolean(raw.existingIsManuallyModified) : null,
  };
}

// Formats data through format date display for display or further processing.
function formatDateDisplay(dateStr: string | null | undefined): string {
  return formatDisplayDate(dateStr, "-");
}

// Renders the holidays page content interface and coordinates its data and user interactions.
function HolidaysPageContent() {
  const currentYear = new Date().getFullYear();
  const searchParams = useSearchParams();
  const router = useRouter();

  // Tab State: "custom" | "cbsl"
  const urlTab = searchParams.get("tab");
  const [activeTab, setActiveTab] = useState<"custom" | "cbsl">(
    urlTab === "cbsl" ? "cbsl" : "custom"
  );

  // Handles the tab change workflow.
  const handleTabChange = (newTab: "custom" | "cbsl") => {
    setActiveTab(newTab);
    const params = new URLSearchParams(window.location.search);
    params.set("tab", newTab);
    router.replace(`/main/hr/holidays?${params.toString()}`, { scroll: false });
  };

  // --------------------------------------------------------------------------
  // TAB 1: CUSTOM HOLIDAYS STATE
  // --------------------------------------------------------------------------
  const [holidays, setHolidays] = useState<Holiday[]>([]);
  const [loading, setLoading] = useState(true);
  const toast = useAppToast();
  const [refreshing, setRefreshing] = useState(false);
  const setApiError = useCallback((msg: string | null) => {
    if (msg) toast.error(msg);
  }, [toast]);
  const setSuccessMessage = useCallback((msg: string | null) => {
    if (msg) toast.success(msg);
  }, [toast]);

  // Filters for Custom Tab
  const [searchQuery, setSearchQuery] = useState("");
  const [selectedYear, setSelectedYear] = useState<string>(String(currentYear));
  const [selectedType, setSelectedType] = useState<string>("ALL");
  const [selectedStatus, setSelectedStatus] = useState<string>("ALL");
  const [selectedCalendarDate, setSelectedCalendarDate] = useState<string | null>(null);

  // Custom Form Modal
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [formData, setFormData] = useState<HolidayFormData>(INITIAL_FORM);
  const [editingHoliday, setEditingHoliday] = useState<Holiday | null>(null);
  const [formSubmitting, setFormSubmitting] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  // Status Toggle Modal
  const [statusModalOpen, setStatusModalOpen] = useState(false);
  const [targetHoliday, setTargetHoliday] = useState<Holiday | null>(null);
  const [statusSubmitting, setStatusSubmitting] = useState(false);

  // Detail Modal
  const [detailModalOpen, setDetailModalOpen] = useState(false);
  const [viewHoliday, setViewHoliday] = useState<Holiday | null>(null);

  const [loadTrigger, setLoadTrigger] = useState(0);

  // --------------------------------------------------------------------------
  // TAB 2: LIVE RETRIEVAL & CBSL IMPORT STATE
  // --------------------------------------------------------------------------
  const [importYear, setImportYear] = useState<number>(currentYear);
  const [importType, setImportType] = useState<"ALL" | "BANK" | "PUBLIC" | "MERCANTILE">("ALL");
  const [importSource, setImportSource] = useState<"ONLINE" | "FILE">("ONLINE");
  const [importFile, setImportFile] = useState<File | null>(null);

  // Live Online Retrieval Result State
  const [showLoading, setShowLoading] = useState(false);
  const [onlineHolidays, setOnlineHolidays] = useState<OnlineHolidayItem[]>([]);
  const [selectedKeys, setSelectedKeys] = useState<Set<string>>(new Set());
  const [sourceMeta, setSourceMeta] = useState<{
    source: string;
    sourceName: string;
    sourceUrl: string;
    lastVerified?: string | null;
    isFallback: boolean;
    officialSourceUnavailable: boolean;
    totalInSource: number;
    attempts: HolidaySourceAttempt[];
    message?: string | null;
  } | null>(null);
  const [importError, setImportError] = useState<string | null>(null);
  const [showAttemptsTrace, setShowAttemptsTrace] = useState(false);

  // Staged Preview Batch State
  const [previewLoading, setPreviewLoading] = useState(false);
  const [previewBatch, setPreviewBatch] = useState<HolidayImportBatchSummary | null>(null);
  const [previewItems, setPreviewItems] = useState<HolidayImportPreviewItem[]>([]);
  const [confirmingImport, setConfirmingImport] = useState(false);

  // History State
  const [historyBatches, setHistoryBatches] = useState<HolidayImportBatchSummary[]>([]);
  const [historyLoading, setHistoryLoading] = useState(false);
  const [selectedHistoryBatch, setSelectedHistoryBatch] = useState<HolidayImportBatchSummary | null>(null);
  const [selectedHistoryItems, setSelectedHistoryItems] = useState<HolidayImportPreviewItem[]>([]);
  const [historyDetailsLoading, setHistoryDetailsLoading] = useState(false);
  const [historyModalOpen, setHistoryModalOpen] = useState(false);

  const fileInputRef = useRef<HTMLInputElement>(null);

  // --------------------------------------------------------------------------
  // DATA FETCHING: CUSTOM HOLIDAYS
  // --------------------------------------------------------------------------
  const handleRefresh = () => {
    setRefreshing(true);
    setLoadTrigger((prev) => prev + 1);
  };

  useEffect(() => {
    let ignore = false;
    // Loads the data needed for load.
    async function load() {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/Holiday/GetHolidayList`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            searchText: searchQuery.trim() || null,
            applicableYear: selectedYear === "ALL" ? null : Number(selectedYear),
            holidayType: selectedType === "ALL" ? null : selectedType,
            isActive: selectedStatus === "ALL" ? null : selectedStatus === "ACTIVE",
          }),
        });

        if (!res.ok) {
          let errMsg = "Failed to load holiday list.";
          try {
            const errData = await res.json();
            if (errData.message) errMsg = errData.message;
          } catch {
            // ignore
          }
          throw new Error(errMsg);
        }

        const json = await res.json();
        const rawList = Array.isArray(json.data) ? json.data : Array.isArray(json) ? json : [];
        if (!ignore) {
          setHolidays(rawList.map((item: Record<string, unknown>) => normalizeHoliday(item)));
          setApiError(null);
          setLoading(false);
          setRefreshing(false);
        }
      } catch (err: unknown) {
        if (!ignore) {
          const msg = err instanceof Error ? err.message : "Error connecting to backend API.";
          setApiError(msg);
          setHolidays([]);
          setLoading(false);
          setRefreshing(false);
        }
      }
    }

    load();
    return () => {
      ignore = true;
    };
  }, [searchQuery, selectedYear, selectedType, selectedStatus, loadTrigger]);

  // Load History Batches for CBSL Tab
  useEffect(() => {
    let ignore = false;
    // Loads the data needed for fetch history.
    async function fetchHistory() {
      if (activeTab !== "cbsl") return;
      setHistoryLoading(true);
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/HolidayImport/GetImportHistory?limit=50`, {
          method: "GET",
          credentials: "include",
        });
        const json = await res.json();
        if (!ignore && res.ok && json.success) {
          setHistoryBatches(Array.isArray(json.data) ? json.data.map(normalizeBatchSummary) : []);
        }
      } catch {
        // ignore
      } finally {
        if (!ignore) setHistoryLoading(false);
      }
    }

    fetchHistory();
    return () => {
      ignore = true;
    };
  }, [activeTab, loadTrigger]);

  // Filtered holidays list taking calendar date selection into account
  const displayedHolidays = useMemo(() => {
    if (!selectedCalendarDate) return holidays;
    return holidays.filter((h) => {
      if (h.holidayDate === selectedCalendarDate) return true;
      if (h.isRecurring && h.holidayDate && selectedCalendarDate) {
        return h.holidayDate.substring(5) === selectedCalendarDate.substring(5);
      }
      return false;
    });
  }, [holidays, selectedCalendarDate]);

  // --------------------------------------------------------------------------
  // HANDLERS: CUSTOM HOLIDAY FORM & ACTIONS
  // --------------------------------------------------------------------------
  const handleOpenAdd = () => {
    setEditingHoliday(null);
    setFormData({
      ...INITIAL_FORM,
      holidayDate: `${currentYear}-01-01`,
      applicableYear: Number(selectedYear === "ALL" ? currentYear : selectedYear),
    });
    setFormError(null);
    setIsModalOpen(true);
  };

  // Handles the open add on date workflow.
  const handleOpenAddOnDate = (dateStr: string) => {
    setEditingHoliday(null);
    const dateYear = dateStr ? Number(dateStr.split("-")[0]) : currentYear;
    setFormData({
      ...INITIAL_FORM,
      holidayDate: dateStr,
      applicableYear: isNaN(dateYear) ? currentYear : dateYear,
    });
    setFormError(null);
    setIsModalOpen(true);
  };

  // Handles the open edit workflow.
  const handleOpenEdit = (h: Holiday) => {
    setEditingHoliday(h);
    setFormData({
      action: "U",
      holidayId: h.holidayID,
      holidayCode: h.holidayCode || "",
      holidayName: h.holidayName,
      holidayDate: h.holidayDate,
      holidayType: h.holidayType,
      description: h.description || "",
      isHalfDay: h.isHalfDay,
      halfDayPeriod: h.halfDayPeriod || "FIRST_HALF",
      isRecurring: h.isRecurring,
      applicableYear: h.applicableYear || Number(h.holidayDate.split("-")[0]),
      isActive: h.isActive,
      isBankHoliday: h.isBankHoliday ?? false,
      isPublicHoliday: h.isPublicHoliday ?? true,
      isMercantileHoliday: h.isMercantileHoliday ?? false,
    });
    setFormError(null);
    setIsModalOpen(true);
  };

  // Handles the open detail workflow.
  const handleOpenDetail = (h: Holiday) => {
    setViewHoliday(h);
    setDetailModalOpen(true);
  };

  // Handles the open status toggle workflow.
  const handleOpenStatusToggle = (h: Holiday) => {
    setTargetHoliday(h);
    setStatusModalOpen(true);
  };

  // Handles the submit form workflow.
  const handleSubmitForm = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    if (!formData.holidayName.trim()) {
      setFormError("Holiday name is required.");
      return;
    }

    if (!formData.holidayDate) {
      setFormError("Holiday date is required.");
      return;
    }

    if (formData.isHalfDay && !formData.halfDayPeriod) {
      setFormError("Half-day period (First Half or Second Half) is required.");
      return;
    }

    setFormSubmitting(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const payload = {
        action: formData.action,
        holidayId: formData.holidayId,
        holidayCode: formData.holidayCode.trim() || null,
        holidayName: formData.holidayName.trim(),
        holidayDate: formData.holidayDate,
        holidayType: formData.holidayType,
        description: formData.description.trim() || null,
        isHalfDay: formData.isHalfDay,
        halfDayPeriod: formData.isHalfDay ? formData.halfDayPeriod : null,
        isRecurring: formData.isRecurring,
        applicableYear: formData.holidayDate ? Number(formData.holidayDate.split("-")[0]) : currentYear,
        isActive: formData.isActive,
        isBankHoliday: formData.isBankHoliday,
        isPublicHoliday: formData.isPublicHoliday,
        isMercantileHoliday: formData.isMercantileHoliday,
      };

      const res = await fetch(`${baseUrl}/api/Holiday/InsertOrUpdateHoliday`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (!res.ok || !data.success) {
        throw new Error(data.message || "Failed to save holiday.");
      }

      setSuccessMessage(formData.action === "I" ? "Holiday added successfully." : "Holiday updated successfully.");
      setTimeout(() => setSuccessMessage(null), 4000);
      setIsModalOpen(false);
      setLoadTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Error saving holiday.";
      setFormError(msg);
    } finally {
      setFormSubmitting(false);
    }
  };

  // Handles the confirm status toggle workflow.
  const handleConfirmStatusToggle = async () => {
    if (!targetHoliday) return;
    setStatusSubmitting(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const newStatus = !targetHoliday.isActive;

      const res = await fetch(`${baseUrl}/api/Holiday/UpdateHolidayStatus`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify({
          holidayId: targetHoliday.holidayID,
          isActive: newStatus,
        }),
      });

      const data = await res.json();
      if (!res.ok || !data.success) {
        throw new Error(data.message || "Failed to update holiday status.");
      }

      setSuccessMessage(newStatus ? "Holiday activated successfully." : "Holiday deactivated successfully.");
      setTimeout(() => setSuccessMessage(null), 4000);
      setStatusModalOpen(false);
      setTargetHoliday(null);
      setLoadTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Error updating holiday status.";
      setApiError(msg);
      setStatusModalOpen(false);
    } finally {
      setStatusSubmitting(false);
    }
  };

  // --------------------------------------------------------------------------
  // HANDLERS: LIVE ONLINE RETRIEVAL & SHOW HOLIDAYS
  // --------------------------------------------------------------------------
  const handleShowHolidays = async () => {
    setShowLoading(true);
    setImportError(null);
    setPreviewBatch(null);
    setPreviewItems([]);

    if (importSource === "ONLINE") {
      try {
        const baseUrl = await getApiBaseUrl();
        const res = await fetch(`${baseUrl}/api/HolidayImport/GetOnlineHolidays`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          credentials: "include",
          body: JSON.stringify({
            year: importYear,
            holidayType: importType,
            preferredSource: "INDUWARA",
          }),
        });

        const data = await res.json();
        if (!res.ok || !data.success) {
          throw new Error(data.message || "Failed to retrieve live holidays from online sources.");
        }

        const items: OnlineHolidayItem[] = Array.isArray(data.holidays) ? data.holidays : [];
        setOnlineHolidays(items);
        setSourceMeta({
          source: data.source,
          sourceName: data.sourceName,
          sourceUrl: data.sourceUrl,
          lastVerified: data.lastVerified,
          isFallback: Boolean(data.isFallback),
          officialSourceUnavailable: Boolean(data.officialSourceUnavailable),
          totalInSource: data.totalInSource || items.length,
          attempts: Array.isArray(data.attempts) ? data.attempts : [],
          message: data.message,
        });

        // Initialize selection: select all actionable items by default
        const initialSelected = new Set<string>();
        items.forEach((h) => {
          if (h.canImport && h.status !== "EXACT_MATCH" && h.status !== "INVALID") {
            initialSelected.add(h.externalKey);
          }
        });
        setSelectedKeys(initialSelected);
      } catch (err: unknown) {
        const msg = err instanceof Error ? err.message : "Error retrieving online holidays.";
        setImportError(msg);
        setOnlineHolidays([]);
        setSourceMeta(null);
      } finally {
        setShowLoading(false);
      }
    } else {
      // FILE IMPORT SOURCE
      if (!importFile) {
        setImportError("Please select a valid CSV or JSON holiday file to upload.");
        setShowLoading(false);
        return;
      }

      try {
        const baseUrl = await getApiBaseUrl();
        const formDataPayload = new FormData();
        formDataPayload.append("file", importFile);
        formDataPayload.append("year", String(importYear));

        const res = await fetch(`${baseUrl}/api/HolidayImport/PreviewHolidayFileImport`, {
          method: "POST",
          credentials: "include",
          body: formDataPayload,
        });

        const data = await res.json();
        if (!res.ok || !data.success) {
          throw new Error(data.message || "Failed to parse uploaded holiday file.");
        }

        // Staged batch preview directly generated for file import
        setPreviewBatch(normalizeBatchSummary(data.batch));
        setPreviewItems(Array.isArray(data.items) ? data.items.map(normalizePreviewItem) : []);
        setSourceMeta({
          source: "FILE",
          sourceName: importFile.name,
          sourceUrl: "",
          isFallback: false,
          officialSourceUnavailable: false,
          totalInSource: data.items?.length || 0,
          attempts: [],
        });
      } catch (err: unknown) {
        const msg = err instanceof Error ? err.message : "Error parsing file.";
        setImportError(msg);
      } finally {
        setShowLoading(false);
      }
    }
  };

  // Toggle row selection for retrieved online holidays
  const handleToggleRowSelection = (key: string) => {
    setSelectedKeys((prev) => {
      const next = new Set(prev);
      if (next.has(key)) {
        next.delete(key);
      } else {
        next.add(key);
      }
      return next;
    });
  };

  // Toggle select-all for eligible online holidays
  const handleToggleSelectAll = (select: boolean) => {
    if (!select) {
      setSelectedKeys(new Set());
    } else {
      const next = new Set<string>();
      onlineHolidays.forEach((h) => {
        if (h.canImport && h.status !== "EXACT_MATCH" && h.status !== "INVALID") {
          next.add(h.externalKey);
        }
      });
      setSelectedKeys(next);
    }
  };

  // --------------------------------------------------------------------------
  // HANDLER: PREVIEW SELECTED ONLINE HOLIDAYS
  // --------------------------------------------------------------------------
  const handlePreviewSelected = async () => {
    const selectedItems = onlineHolidays.filter((h) => selectedKeys.has(h.externalKey));
    if (selectedItems.length === 0) {
      setImportError("Please select at least one holiday to generate an import preview.");
      return;
    }

    setPreviewLoading(true);
    setImportError(null);

    try {
      const baseUrl = await getApiBaseUrl();
      const payload = {
        year: importYear,
        sourceMode: sourceMeta?.source === "INDUWARA" ? "INDUWARA" : "CBSL_WEB",
        sourceUrl: sourceMeta?.sourceUrl || "",
        sourceName: sourceMeta?.sourceName || "Central Bank of Sri Lanka",
        holidays: selectedItems,
      };

      const res = await fetch(`${baseUrl}/api/HolidayImport/PreviewOnlineImport`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (!res.ok || !data.success) {
        throw new Error(data.message || "Failed to generate staged preview batch.");
      }

      setPreviewBatch(normalizeBatchSummary(data.batch));
      setPreviewItems(Array.isArray(data.items) ? data.items.map(normalizePreviewItem) : []);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Error generating preview.";
      setImportError(msg);
    } finally {
      setPreviewLoading(false);
    }
  };

  // Override action within the staged preview
  const handleItemActionChange = (itemId: number, newAction: "IMPORT" | "SKIP" | "OVERWRITE" | "MERGE") => {
    setPreviewItems((prev) =>
      prev.map((item) => {
        if (item.itemId === itemId) {
          return {
            ...item,
            selectedAction: newAction,
            isSelected: newAction !== "SKIP",
          };
        }
        return item;
      })
    );
  };

  // Handles the toggle preview item selection workflow.
  const handleTogglePreviewItemSelection = (itemId: number) => {
    setPreviewItems((prev) =>
      prev.map((item) =>
        item.itemId === itemId ? { ...item, isSelected: !item.isSelected } : item
      )
    );
  };

  // --------------------------------------------------------------------------
  // HANDLER: CONFIRM IMPORT
  // --------------------------------------------------------------------------
  const handleConfirmImport = async () => {
    if (!previewBatch) return;

    const selectedCount = previewItems.filter((i) => i.isSelected && i.selectedAction !== "SKIP").length;
    if (selectedCount === 0) {
      setImportError("No holidays are selected for import or synchronization.");
      return;
    }

    setConfirmingImport(true);
    setImportError(null);

    try {
      const baseUrl = await getApiBaseUrl();
      const payload = {
        batchId: previewBatch.batchId,
        decisions: previewItems.map((i) => ({
          itemId: i.itemId,
          selectedAction: i.selectedAction,
          isSelected: i.isSelected,
        })),
      };

      const res = await fetch(`${baseUrl}/api/HolidayImport/ConfirmCbslHolidayImport`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        credentials: "include",
        body: JSON.stringify(payload),
      });

      const data = await res.json();
      if (!res.ok || !data.success) {
        throw new Error(data.message || "Failed to confirm holiday import batch.");
      }

      const inserted = data.data?.InsertedCount ?? data.data?.insertedCount ?? 0;
      const updated = data.data?.UpdatedCount ?? data.data?.updatedCount ?? 0;
      const merged = data.data?.MergedCount ?? data.data?.mergedCount ?? 0;
      const skipped = data.data?.SkippedCount ?? data.data?.skippedCount ?? 0;

      setSuccessMessage(
        `Import confirmed successfully! Inserted: ${inserted}, Updated: ${updated}, Merged Dates: ${merged}, Skipped: ${skipped}.`
      );
      setTimeout(() => setSuccessMessage(null), 5000);

      // Reset preview and refresh calendar
      setPreviewBatch(null);
      setPreviewItems([]);
      setOnlineHolidays([]);
      setSourceMeta(null);
      setLoadTrigger((prev) => prev + 1);
    } catch (err: unknown) {
      const msg = err instanceof Error ? err.message : "Error confirming import.";
      setImportError(msg);
    } finally {
      setConfirmingImport(false);
    }
  };

  // Handles the view history details workflow.
  const handleViewHistoryDetails = async (batch: HolidayImportBatchSummary) => {
    const normalized = normalizeBatchSummary({ ...batch });
    setSelectedHistoryBatch(normalized);
    setHistoryDetailsLoading(true);
    setHistoryModalOpen(true);
    try {
      const baseUrl = await getApiBaseUrl();
      const res = await fetch(`${baseUrl}/api/HolidayImport/GetImportBatchDetails?batchId=${normalized.batchId}`, {
        method: "GET",
        credentials: "include",
      });
      const json = await res.json();
      if (res.ok && json.success) {
        if (json.batch) {
          setSelectedHistoryBatch(normalizeBatchSummary(json.batch));
        }
        setSelectedHistoryItems(Array.isArray(json.items) ? json.items.map((it: Record<string, unknown>) => normalizePreviewItem(it)) : []);
      }
    } catch {
      // ignore
    } finally {
      setHistoryDetailsLoading(false);
    }
  };

  // Sample CSV / JSON downloads containing official Sri Lankan Poya & Public Holidays
  const handleDownloadSampleCsv = () => {
    const csvHeader = "Date,HolidayName,Classification\n";
    const sampleRows = [
      `January 03, ${importYear},Duruthu Full Moon Poya Day,B. P.`,
      `January 15, ${importYear},Tamil Thai Pongal Day,B. P. M.`,
      `February 01, ${importYear},Navam Full Moon Poya Day,B. P.`,
      `February 04, ${importYear},National Day,B. P. M.`,
      `March 03, ${importYear},Medin Full Moon Poya Day,B. P.`,
      `April 01, ${importYear},Bak Full Moon Poya Day,B. P.`,
      `April 13, ${importYear},Day prior to Sinhala & Tamil New Year Day,B. P. M.`,
      `April 14, ${importYear},Sinhala & Tamil New Year Day,B. P. M.`,
      `May 01, ${importYear},May Day,B. P. M.`,
      `May 01, ${importYear},Vesak Full Moon Poya Day,B. P. M.`,
      `May 02, ${importYear},Day following Vesak Full Moon Poya Day,B. P. M.`,
      `May 31, ${importYear},Poson Full Moon Poya Day,B. P.`,
      `June 29, ${importYear},Esala Full Moon Poya Day,B. P.`,
      `July 28, ${importYear},Nikini Full Moon Poya Day,B. P.`,
      `August 27, ${importYear},Binara Full Moon Poya Day,B. P.`,
      `September 26, ${importYear},Vap Full Moon Poya Day,B. P.`,
      `November 08, ${importYear},Deepawali Festival Day,B. P.`,
      `November 24, ${importYear},Ill Full Moon Poya Day,B. P.`,
      `December 23, ${importYear},Unduwap Full Moon Poya Day,B. P.`,
      `December 25, ${importYear},Christmas Day,B. P. M.`,
    ].join("\n");
    const blob = new Blob([csvHeader + sampleRows], { type: "text/csv;charset=utf-8;" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.setAttribute("download", `SriLankan_Poya_And_Public_Holidays_${importYear}.csv`);
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
  };

  // Handles the download sample json workflow.
  const handleDownloadSampleJson = () => {
    const sampleData = [
      { date: `${importYear}-01-03`, holidayName: "Duruthu Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-01-15`, holidayName: "Tamil Thai Pongal Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: true },
      { date: `${importYear}-02-01`, holidayName: "Navam Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-02-04`, holidayName: "National Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: true },
      { date: `${importYear}-03-03`, holidayName: "Medin Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-04-01`, holidayName: "Bak Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-04-13`, holidayName: "Day prior to Sinhala & Tamil New Year Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: true },
      { date: `${importYear}-04-14`, holidayName: "Sinhala & Tamil New Year Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: true },
      { date: `${importYear}-05-01`, holidayName: "May Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: true },
      { date: `${importYear}-05-01`, holidayName: "Vesak Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: true },
      { date: `${importYear}-05-02`, holidayName: "Day following Vesak Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: true },
      { date: `${importYear}-05-31`, holidayName: "Poson Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-06-29`, holidayName: "Esala Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-07-28`, holidayName: "Nikini Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-08-27`, holidayName: "Binara Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-09-26`, holidayName: "Vap Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-11-08`, holidayName: "Deepawali Festival Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-11-24`, holidayName: "Ill Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-12-23`, holidayName: "Unduwap Full Moon Poya Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: false },
      { date: `${importYear}-12-25`, holidayName: "Christmas Day", isBankHoliday: true, isPublicHoliday: true, isMercantileHoliday: true },
    ];
    const blob = new Blob([JSON.stringify(sampleData, null, 2)], { type: "application/json" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.setAttribute("download", `SriLankan_Poya_And_Public_Holidays_${importYear}.json`);
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
  };

  // Metrics computation for Custom Holidays Tab
  const metrics = useMemo(() => {
    const total = holidays.length;
    const active = holidays.filter((h) => h.isActive).length;
    const inactive = total - active;
    const fullDay = holidays.filter((h) => !h.isHalfDay).length;
    const halfDay = holidays.filter((h) => h.isHalfDay).length;
    const cbslCount = holidays.filter((h) => h.sourceType === "CBSL" || h.sourceType === "INDUWARA").length;
    return { total, active, inactive, fullDay, halfDay, cbslCount };
  }, [holidays]);

  // Latest sync batch timestamp
  const latestSyncTimestamp = useMemo(() => {
    const confirmed = historyBatches.find((b) => b.status === "CONFIRMED");
    return confirmed?.confirmedDate ? formatDateDisplay(confirmed.confirmedDate) : null;
  }, [historyBatches]);

  // Count actionable selected rows in online grid
  const eligibleSelectedCount = useMemo(() => {
    return onlineHolidays.filter(
      (h) => selectedKeys.has(h.externalKey) && h.canImport && h.status !== "EXACT_MATCH" && h.status !== "INVALID"
    ).length;
  }, [onlineHolidays, selectedKeys]);

  const [highlightedCandidateDate, setHighlightedCandidateDate] = useState<string | null>(null);

  // Handles the locate preview item workflow.
  const handleLocatePreviewItem = (dateStr: string) => {
    setHighlightedCandidateDate(dateStr);
    setSelectedCalendarDate(dateStr);
    if (typeof window !== "undefined") {
      setTimeout(() => {
        const element = document.getElementById(`preview-row-${dateStr}`);
        if (element) {
          element.scrollIntoView({ behavior: "smooth", block: "center" });
        }
      }, 50);
    }
  };

  // Derive preview candidates for the shared calendar
  const previewCandidates = useMemo<CalendarPreviewCandidate[]>(() => {
    if (previewItems.length > 0) {
      return previewItems
        .filter((item) => item.normalizedDate && item.isSelected && item.selectedAction !== "SKIP")
        .map((item) => ({
          date: item.normalizedDate!,
          name: item.normalizedHolidayName,
          sourceType:
            previewBatch?.sourceMode === "CBSL_WEB"
              ? "CBSL"
              : previewBatch?.sourceMode === "INDUWARA"
              ? "INDUWARA"
              : previewBatch?.sourceMode || "CBSL",
          isBankHoliday: item.isBankHoliday,
          isPublicHoliday: item.isPublicHoliday,
          isMercantileHoliday: item.isMercantileHoliday,
          status: item.itemStatus,
          isSelected: item.isSelected,
          action: item.selectedAction,
        }));
    }
    if (onlineHolidays.length > 0) {
      return onlineHolidays
        .filter((item) => item.holidayDate && selectedKeys.has(item.externalKey))
        .map((item) => ({
          date: item.holidayDate,
          name: item.holidayName,
          sourceType: item.sourceType,
          isBankHoliday: item.isBankHoliday,
          isPublicHoliday: item.isPublicHoliday,
          isMercantileHoliday: item.isMercantileHoliday,
          status: item.status,
          isSelected: selectedKeys.has(item.externalKey),
        }));
    }
    return [];
  }, [previewItems, previewBatch, onlineHolidays, selectedKeys]);

  // Weekly Holidays Configuration State (persisted in localStorage)
  const [weeklySchedule, setWeeklySchedule] = useState<WeeklyHolidayDay[]>(DEFAULT_WEEKLY_HOLIDAYS);

  useEffect(() => {
    try {
      const saved = localStorage.getItem(STORAGE_KEY_WEEKLY_HOLIDAYS);
      if (saved) {
        const parsed = JSON.parse(saved);
        if (Array.isArray(parsed) && parsed.length === 7) {
          queueMicrotask(() => {
            setWeeklySchedule(parsed);
          });
        }
      }
    } catch {
      // fallback to default
    }
  }, []);

  const workingDaysCount = useMemo(() => {
    return 7 - weeklySchedule.filter((d) => d.isHoliday).length;
  }, [weeklySchedule]);

  const weeklyHolidayIndices = useMemo(() => {
    return weeklySchedule.filter((d) => d.isHoliday).map((d) => d.dayIndex);
  }, [weeklySchedule]);

  const isWeeklyHoliday = useMemo(() => {
    const holidayDayIndices = new Set(weeklyHolidayIndices);
    return (dateStr: string | null | undefined): boolean => {
      if (!dateStr) return false;
      const parts = dateStr.split("-").map(Number);
      if (parts.length < 3 || isNaN(parts[0])) return false;
      const d = new Date(parts[0], parts[1] - 1, parts[2]);
      return holidayDayIndices.has(d.getDay());
    };
  }, [weeklyHolidayIndices]);

  return (
    <AuthGuardAccess requiredPermission={ACCESS_ID.HOLIDAYS}>
      <PageShell>
        <DarkPageHeader
          icon={<CalendarDays className="w-4 h-4 text-blue-400" />}
          breadcrumbs={["HR Management", "Holiday Management"]}
          pageTitle="Holiday Management"
          description="Manage organizational custom holidays and synchronize official Central Bank of Sri Lanka (CBSL) holidays."
          onRefresh={handleRefresh}
          isRefreshing={refreshing}
        />

        <div className="w-full max-w-none mt-2">
          {/* ================================================================ */}
          {/* COMPACT TOP SUMMARY / METRICS BAR                                */}
          {/* ================================================================ */}
          <div className="bg-white rounded-xl border border-slate-200 p-2 sm:p-2.5 shadow-2xs mb-2.5 flex flex-col md:flex-row items-center justify-between gap-2.5">
            {/* Left: Today & Working Pattern */}
            <div className="flex items-center gap-2.5 w-full md:w-auto">
              <div className="w-8 h-8 rounded-lg bg-blue-50 flex items-center justify-center text-blue-600 shrink-0 border border-blue-100">
                <CalendarDays className="w-4 h-4" />
              </div>
              <div>
                <div className="flex items-center gap-2">
                  <span className="text-xs font-bold text-slate-900">
                    {new Date().toLocaleDateString("en-US", { weekday: "short", month: "short", day: "numeric", year: "numeric" })}
                  </span>
                  <span className="text-[10px] font-semibold px-2 py-0.5 rounded-full bg-slate-100 text-slate-700 border border-slate-200">
                    {workingDaysCount} Working {workingDaysCount === 1 ? "Day" : "Days"} / Wk
                  </span>
                </div>
                <p className="text-[10.5px] text-slate-500 mt-0.5">
                  Operational calendar reflects saved organizational & imported Sri Lankan gazetted holidays.
                </p>
              </div>
            </div>

            {/* Center/Right: Key Metrics Chips & Actions */}
            <div className="flex items-center gap-1.5 sm:gap-2 flex-wrap justify-end w-full md:w-auto">
              <div className="flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-slate-50 border border-slate-200 text-xs">
                <span className="text-slate-500 font-medium">Total:</span>
                <strong className="text-slate-900">{metrics.total}</strong>
              </div>

              <div className="flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-emerald-50/70 border border-emerald-200 text-xs text-emerald-800">
                <span className="w-1.5 h-1.5 rounded-full bg-emerald-500" />
                <span className="font-medium">Active:</span>
                <strong className="text-emerald-700">{metrics.active}</strong>
              </div>

              <div className="flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-purple-50/70 border border-purple-200 text-xs text-purple-800">
                <span className="font-medium">Full-Day:</span>
                <strong className="text-purple-700">{metrics.fullDay}</strong>
              </div>

              <div className="flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-amber-50/70 border border-amber-200 text-xs text-amber-800">
                <span className="font-medium">Half-Day:</span>
                <strong className="text-amber-700">{metrics.halfDay}</strong>
              </div>

              {latestSyncTimestamp && (
                <div className="hidden lg:flex items-center gap-1 px-2 py-1 rounded-lg bg-slate-50 border border-slate-200 text-[10.5px] text-slate-500">
                  <Clock className="w-3 h-3 text-slate-400" />
                  <span>Sync: <strong>{latestSyncTimestamp}</strong></span>
                </div>
              )}

              <button
                type="button"
                onClick={handleRefresh}
                disabled={refreshing}
                className="flex items-center gap-1 px-2.5 py-1 text-xs font-semibold text-slate-700 bg-slate-100 hover:bg-slate-200 rounded-lg transition-colors disabled:opacity-50"
                title="Refresh holiday data"
              >
                <RefreshCw className={`w-3 h-3 ${refreshing ? "animate-spin text-blue-600" : "text-slate-600"}`} />
                <span>Refresh</span>
              </button>
            </div>
          </div>

          {/* ================================================================ */}
          {/* UNIFIED 12-COLUMN WORKSPACE: PERSISTENT LEFT RAIL + RIGHT TABS   */}
          {/* ================================================================ */}
          <div className="grid grid-cols-1 lg:grid-cols-12 gap-2.5 lg:gap-3 items-start">
            {/* Common Left Rail: Sticky, Persistent across Custom & CBSL Tabs */}
            <div className="lg:col-span-4 xl:col-span-3 space-y-2 lg:sticky lg:top-2 self-start">
              <WeeklyWorkingPatternSummary
                schedule={weeklySchedule}
                onChange={(updated) => setWeeklySchedule(updated)}
                canManage={true}
              />

              <HolidayCalendar
                holidays={holidays}
                previewCandidates={previewCandidates}
                activeTab={activeTab}
                weeklyHolidayIndices={weeklyHolidayIndices}
                loading={loading}
                apiError={null}
                onRefresh={handleRefresh}
                selectedDate={selectedCalendarDate}
                onSelectDate={setSelectedCalendarDate}
                onAddHoliday={handleOpenAddOnDate}
                onViewHoliday={handleOpenDetail}
                onEditHoliday={handleOpenEdit}
                onToggleStatus={handleOpenStatusToggle}
                onLocatePreviewItem={handleLocatePreviewItem}
                canManage={true}
                filterYear={selectedYear}
                onYearChange={(newYear) => setSelectedYear(String(newYear))}
                filterStatus={selectedStatus}
                filterType={selectedType}
                searchQuery={searchQuery}
              />
            </div>

            {/* Main Right Rail: Primary Tabs & Active Tab Workspace */}
            <div className="lg:col-span-8 xl:col-span-9 min-w-0 space-y-2.5">
              {/* Primary Tabs */}
              <div className="bg-white rounded-xl border border-slate-200 p-1 shadow-2xs flex flex-col sm:flex-row items-center justify-between gap-2">
                <div className="flex items-center gap-1.5 w-full sm:w-auto">
                  <button
                    type="button"
                    onClick={() => handleTabChange("custom")}
                    className={`flex-1 sm:flex-none flex items-center justify-center gap-2 px-5 py-2 rounded-xl text-xs sm:text-sm font-semibold transition-all ${
                      activeTab === "custom"
                        ? "bg-blue-600 text-white shadow-xs shadow-blue-500/20"
                        : "text-slate-600 hover:text-slate-900 hover:bg-slate-100/80"
                    }`}
                  >
                    <CalendarDays className="w-4 h-4" />
                    <span>Custom Holidays</span>
                    <span
                      className={`text-xs px-2 py-0.5 rounded-full font-bold ${
                        activeTab === "custom"
                          ? "bg-white/20 text-white"
                          : "bg-slate-100 text-slate-600 border border-slate-200"
                      }`}
                    >
                      {metrics.total}
                    </span>
                  </button>

                  <button
                    type="button"
                    onClick={() => handleTabChange("cbsl")}
                    className={`flex-1 sm:flex-none flex items-center justify-center gap-2 px-5 py-2 rounded-xl text-xs sm:text-sm font-semibold transition-all ${
                      activeTab === "cbsl"
                        ? "bg-blue-600 text-white shadow-xs shadow-blue-500/20"
                        : "text-slate-600 hover:text-slate-900 hover:bg-slate-100/80"
                    }`}
                  >
                    <DownloadCloud className="w-4 h-4" />
                    <span>CBSL Holidays</span>
                    {previewBatch ? (
                      <span className="text-[10px] px-2 py-0.5 rounded-full font-bold bg-amber-400 text-slate-900 animate-pulse">
                        Preview Ready
                      </span>
                    ) : previewCandidates.length > 0 ? (
                      <span className="text-[10px] px-2 py-0.5 rounded-full font-bold bg-blue-100 text-blue-800">
                        {previewCandidates.length} Candidates
                      </span>
                    ) : null}
                  </button>
                </div>

                <div className="hidden sm:flex items-center gap-2 text-xs text-slate-500 pr-2">
                  {activeTab === "custom" ? (
                    <span>Managing {displayedHolidays.length} visible operational holiday records</span>
                  ) : (
                    <span>Official CBSL & Gazetted Holiday synchronization engine</span>
                  )}
                </div>
              </div>

              {/* TAB 1: CUSTOM HOLIDAYS WORKSPACE */}
              {activeTab === "custom" && (
                <div className="space-y-4 animate-fade-in">
                  {/* Filters & Action Bar */}
                  <div className="bg-white p-3.5 rounded-2xl border border-slate-200 shadow-2xs flex flex-col md:flex-row items-center justify-between gap-3">
                    <div className="flex flex-wrap items-center gap-2.5 w-full md:w-auto">
                      {/* Search */}
                      <div className="relative flex-1 sm:w-52">
                        <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
                        <input
                          type="text"
                          placeholder="Search holidays..."
                          value={searchQuery}
                          onChange={(e) => setSearchQuery(e.target.value)}
                          className="w-full pl-9 pr-3 py-2 text-xs border border-slate-300 rounded-xl focus:outline-none focus:ring-2 focus:ring-blue-500 bg-slate-50/50"
                        />
                      </div>

                      {/* Year Stepper < 2026 > */}
                      <div className="flex items-center bg-slate-50 rounded-xl border border-slate-200 p-0.5 text-xs">
                        <button
                          type="button"
                          onClick={() => {
                            const y = selectedYear === "ALL" ? currentYear : parseInt(selectedYear, 10);
                            setSelectedYear(String(y - 1));
                          }}
                          className="p-1 hover:bg-slate-200 rounded-lg text-slate-600 transition-colors"
                          title="Previous Year"
                        >
                          <ChevronLeft className="w-3.5 h-3.5" />
                        </button>
                        <select
                          value={selectedYear}
                          onChange={(e) => setSelectedYear(e.target.value)}
                          className="px-2 py-1 text-xs font-semibold bg-transparent border-0 focus:ring-0 text-slate-800 cursor-pointer"
                        >
                          <option value="ALL">All Years</option>
                          {[currentYear - 2, currentYear - 1, currentYear, currentYear + 1, currentYear + 2].map((y) => (
                            <option key={y} value={y}>
                              {y}
                            </option>
                          ))}
                        </select>
                        <button
                          type="button"
                          onClick={() => {
                            const y = selectedYear === "ALL" ? currentYear : parseInt(selectedYear, 10);
                            setSelectedYear(String(y + 1));
                          }}
                          className="p-1 hover:bg-slate-200 rounded-lg text-slate-600 transition-colors"
                          title="Next Year"
                        >
                          <ChevronRight className="w-3.5 h-3.5" />
                        </button>
                      </div>

                      {/* Type Filter */}
                      <select
                        value={selectedType}
                        onChange={(e) => setSelectedType(e.target.value)}
                        className="px-3 py-2 text-xs border border-slate-300 rounded-xl focus:outline-none focus:ring-2 focus:ring-blue-500 bg-white"
                      >
                        <option value="ALL">All Types</option>
                        <option value="PUBLIC">Public</option>
                        <option value="COMPANY">Company</option>
                        <option value="MERCANTILE">Mercantile</option>
                        <option value="BANK">Bank</option>
                        <option value="OPTIONAL">Optional</option>
                      </select>

                      {/* Segmented Status Selector */}
                      <div className="inline-flex rounded-xl bg-slate-100 p-0.5 border border-slate-200 text-xs font-medium">
                        <button
                          type="button"
                          onClick={() => setSelectedStatus("ACTIVE")}
                          className={`px-2.5 py-1.5 rounded-lg transition-all ${
                            selectedStatus === "ACTIVE"
                              ? "bg-white text-emerald-700 font-bold shadow-2xs"
                              : "text-slate-600 hover:text-slate-900"
                          }`}
                        >
                          Active ({metrics.active})
                        </button>
                        <button
                          type="button"
                          onClick={() => setSelectedStatus("INACTIVE")}
                          className={`px-2.5 py-1.5 rounded-lg transition-all ${
                            selectedStatus === "INACTIVE"
                              ? "bg-white text-slate-800 font-bold shadow-2xs"
                              : "text-slate-600 hover:text-slate-900"
                          }`}
                        >
                          Inactive ({metrics.inactive})
                        </button>
                        <button
                          type="button"
                          onClick={() => setSelectedStatus("ALL")}
                          className={`px-2.5 py-1.5 rounded-lg transition-all ${
                            selectedStatus === "ALL"
                              ? "bg-white text-blue-700 font-bold shadow-2xs"
                              : "text-slate-600 hover:text-slate-900"
                          }`}
                        >
                          All ({metrics.total})
                        </button>
                      </div>
                    </div>

                    <div className="flex items-center gap-2 w-full md:w-auto justify-end">
                      <button
                        type="button"
                        onClick={() => handleTabChange("cbsl")}
                        className="flex items-center gap-1.5 px-3 py-2 bg-slate-100 hover:bg-slate-200 text-slate-700 rounded-xl text-xs font-semibold border border-slate-200 transition-colors"
                        title="Import official holidays from CBSL"
                      >
                        <DownloadCloud className="w-3.5 h-3.5 text-blue-600" />
                        <span>Import Holidays</span>
                      </button>

                      <button
                        type="button"
                        onClick={handleOpenAdd}
                        className="flex items-center gap-1.5 px-4 py-2 bg-blue-600 text-white rounded-xl text-xs font-semibold hover:bg-blue-700 shadow-2xs shadow-blue-500/20 transition-all"
                      >
                        <Plus className="w-4 h-4" />
                        <span>Add Holiday</span>
                      </button>
                    </div>
                  </div>

                  {/* Active Calendar Date Filter Banner */}
                  {selectedCalendarDate && (
                    <div className="flex items-center justify-between p-3.5 bg-blue-50/90 border border-blue-200/90 rounded-2xl text-xs text-blue-950 shadow-2xs animate-fade-in">
                      <div className="flex items-center gap-2">
                        <div className="w-7 h-7 rounded-lg bg-blue-600 text-white flex items-center justify-center shrink-0 shadow-2xs">
                          <CalendarDays className="w-4 h-4" />
                        </div>
                        <div>
                          <p className="font-bold text-slate-900">
                            Filtered by Date: {formatDateDisplay(selectedCalendarDate)}
                          </p>
                          <p className="text-[11px] text-blue-700">
                            {displayedHolidays.length}{" "}
                            {displayedHolidays.length === 1 ? "record found" : "records found"} on this date
                          </p>
                        </div>
                      </div>
                      <button
                        type="button"
                        onClick={() => setSelectedCalendarDate(null)}
                        className="inline-flex items-center gap-1 px-3 py-1.5 text-xs font-semibold text-blue-800 bg-white hover:bg-blue-100/80 rounded-xl border border-blue-200 transition-colors shadow-2xs"
                        title="Clear calendar date filter"
                      >
                        <X className="w-3.5 h-3.5" />
                        <span>Show All Dates</span>
                      </button>
                    </div>
                  )}

                  {/* Holidays Table */}
                  <div className="bg-white rounded-2xl border border-slate-200 shadow-sm overflow-hidden">
                    <div className="overflow-x-auto">
                      <table className="w-full text-left text-xs text-slate-600">
                        <thead className="bg-slate-50/80 text-[11px] font-bold uppercase tracking-wider text-slate-500 border-b border-slate-200">
                          <tr>
                            <th className="py-3 px-4">Date & Day</th>
                            <th className="py-3 px-4">Holiday Name & Classification</th>
                            <th className="py-3 px-4">Code</th>
                            <th className="py-3 px-4">Type</th>
                            <th className="py-3 px-4">Duration</th>
                            <th className="py-3 px-4">Recurrence</th>
                            <th className="py-3 px-4">Status</th>
                            <th className="py-3 px-4 text-right">Actions</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-slate-100">
                          {loading ? (
                            <tr>
                              <td colSpan={8} className="py-12 text-center text-slate-400">
                                <RefreshCw className="w-6 h-6 animate-spin mx-auto mb-2 text-blue-500" />
                                Loading organizational holidays...
                              </td>
                            </tr>
                          ) : displayedHolidays.length === 0 ? (
                            <tr>
                              <td colSpan={8} className="py-12 text-center text-slate-400">
                                <CalendarDays className="w-10 h-10 mx-auto mb-2 text-slate-300" />
                                {selectedCalendarDate
                                  ? `No holidays scheduled on ${formatDateDisplay(selectedCalendarDate)}.`
                                  : "No holidays found matching the current filters."}
                              </td>
                            </tr>
                          ) : (
                            displayedHolidays.map((h, i) => (
                              <tr
                                key={
                                  h.holidayID != null
                                    ? `holiday-${h.holidayID}`
                                    : `holiday-index-${i}`
                                }
                                className="hover:bg-slate-50/70 transition-colors"
                              >
                                <td className="py-3.5 px-4 font-semibold text-slate-900 whitespace-nowrap">
                                  <div>{formatDateDisplay(h.holidayDate)}</div>
                                  {isWeeklyHoliday(h.holidayDate) && (
                                    <span className="inline-block mt-0.5 px-1.5 py-0.5 rounded text-[9px] font-semibold bg-slate-200 text-slate-700">
                                      Weekly holiday
                                    </span>
                                  )}
                                </td>

                                <td className="py-3.5 px-4">
                                  <div className="flex items-center gap-2 flex-wrap">
                                    <span className="font-semibold text-slate-900">{h.holidayName}</span>
                                    {h.sourceType === "CBSL" ? (
                                      <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-blue-50 text-blue-700 border border-blue-200">
                                        <DownloadCloud className="w-2.5 h-2.5" />
                                        from CBSL
                                      </span>
                                    ) : h.sourceType === "INDUWARA" ? (
                                      <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-amber-50 text-amber-800 border border-amber-200">
                                        <Globe className="w-2.5 h-2.5 text-amber-600" />
                                        from Induwara
                                      </span>
                                    ) : (
                                      <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-slate-100 text-slate-600 border border-slate-200">
                                        Manual
                                      </span>
                                    )}

                                    {h.isManuallyModified && (
                                      <span className="px-1.5 py-0.5 rounded text-[9px] font-bold bg-amber-50 text-amber-700 border border-amber-200">
                                        Customized
                                      </span>
                                    )}
                                  </div>

                                  <div className="flex items-center gap-1.5 mt-1">
                                    {h.isBankHoliday && (
                                      <span className="px-1.5 py-0.5 text-[9px] font-bold bg-blue-100 text-blue-800 rounded">
                                        Bank
                                      </span>
                                    )}
                                    {h.isPublicHoliday && (
                                      <span className="px-1.5 py-0.5 text-[9px] font-bold bg-emerald-100 text-emerald-800 rounded">
                                        Public
                                      </span>
                                    )}
                                    {h.isMercantileHoliday && (
                                      <span className="px-1.5 py-0.5 text-[9px] font-bold bg-amber-100 text-amber-800 rounded">
                                        Mercantile
                                      </span>
                                    )}
                                  </div>
                                </td>

                                <td className="py-3.5 px-4 font-mono text-[11px] text-slate-500">
                                  {h.holidayCode || "-"}
                                </td>

                                <td className="py-3.5 px-4">
                                  <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-slate-100 text-slate-700 border border-slate-200">
                                    {h.holidayType}
                                  </span>
                                </td>

                                <td className="py-3.5 px-4 whitespace-nowrap">
                                  {h.isHalfDay ? (
                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold bg-amber-50 text-amber-800 border border-amber-200">
                                      <Clock className="w-3 h-3 text-amber-600" />
                                      Half-Day ({h.halfDayPeriod === "FIRST_HALF" ? "1st Half" : "2nd Half"})
                                    </span>
                                  ) : (
                                    <span className="text-slate-600">Full-Day</span>
                                  )}
                                </td>

                                <td className="py-3.5 px-4 whitespace-nowrap">
                                  {h.isRecurring ? (
                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold bg-indigo-50 text-indigo-700 border border-indigo-200">
                                      <Repeat className="w-3 h-3" />
                                      Annually
                                    </span>
                                  ) : (
                                    <span className="text-slate-400">One-time</span>
                                  )}
                                </td>

                                <td className="py-3.5 px-4 whitespace-nowrap">
                                  {h.isActive ? (
                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-50 text-emerald-700 border border-emerald-200">
                                      <span className="w-1.5 h-1.5 rounded-full bg-emerald-500" />
                                      Active
                                    </span>
                                  ) : (
                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-slate-100 text-slate-500 border border-slate-200">
                                      <span className="w-1.5 h-1.5 rounded-full bg-slate-400" />
                                      Inactive
                                    </span>
                                  )}
                                </td>

                                <td className="py-3.5 px-4 text-right whitespace-nowrap">
                                  <div className="flex items-center justify-end gap-1.5">
                                    <button
                                      type="button"
                                      onClick={() => handleOpenDetail(h)}
                                      className="p-1.5 text-slate-500 hover:text-blue-600 hover:bg-blue-50 rounded-lg transition-colors"
                                      title="View holiday details"
                                    >
                                      <Eye className="w-4 h-4" />
                                    </button>
                                    <button
                                      type="button"
                                      onClick={() => handleOpenEdit(h)}
                                      className="p-1.5 text-slate-500 hover:text-amber-600 hover:bg-amber-50 rounded-lg transition-colors"
                                      title="Edit holiday"
                                    >
                                      <Edit2 className="w-4 h-4" />
                                    </button>
                                    <button
                                      type="button"
                                      onClick={() => handleOpenStatusToggle(h)}
                                      className={`p-1.5 rounded-lg transition-colors ${
                                        h.isActive
                                          ? "text-slate-500 hover:text-red-600 hover:bg-red-50"
                                          : "text-slate-500 hover:text-emerald-600 hover:bg-emerald-50"
                                      }`}
                                      title={h.isActive ? "Deactivate holiday" : "Activate holiday"}
                                    >
                                      <Power className="w-4 h-4" />
                                    </button>
                                  </div>
                                </td>
                              </tr>
                            ))
                          )}
                        </tbody>
                      </table>
                    </div>
                  </div>
                </div>
              )}

          {/* ================================================================ */}
          {/* TAB 2: CBSL / LIVE SRI LANKAN HOLIDAYS IMPORT                    */}
          {/* ================================================================ */}
          {activeTab === "cbsl" && (
            <div className="space-y-6 animate-fade-in">
              {/* Top Card: Import Controls matching Reference UI */}
              <div className="bg-white p-5 rounded-2xl border border-slate-200 shadow-sm space-y-4">
                <div className="flex flex-col lg:flex-row items-start lg:items-center justify-between gap-4 pb-4 border-b border-slate-100">
                  <div>
                    <h3 className="text-base font-bold text-slate-900">Sri Lankan Official Holiday & Poya Day Retrieval</h3>
                    <p className="text-xs text-slate-500 mt-0.5">
                      Retrieve gazetted bank, public, mercantile holidays and all 12 Full Moon Poya Days from official online sources or local file.
                    </p>
                  </div>

                  {/* Year Stepper */}
                  <div className="flex items-center gap-2">
                    <span className="text-xs font-semibold text-slate-500 mr-1">Calendar Year:</span>
                    <div className="flex items-center bg-slate-100 rounded-xl p-1 border border-slate-200">
                      <button
                        type="button"
                        onClick={() => setImportYear((y) => Math.max(2000, y - 1))}
                        className="p-1.5 text-slate-600 hover:text-slate-900 hover:bg-white rounded-lg transition-colors shadow-sm"
                        title="Previous year"
                      >
                        <ChevronLeft className="w-4 h-4" />
                      </button>
                      <span className="px-4 text-sm font-bold text-slate-900 tracking-wide">
                        {importYear}
                      </span>
                      <button
                        type="button"
                        onClick={() => setImportYear((y) => Math.min(2100, y + 1))}
                        className="p-1.5 text-slate-600 hover:text-slate-900 hover:bg-white rounded-lg transition-colors shadow-sm"
                        title="Next year"
                      >
                        <ChevronRight className="w-4 h-4" />
                      </button>
                    </div>
                  </div>
                </div>

                {/* Import Selectors & Action Controls */}
                <div className="grid grid-cols-1 md:grid-cols-3 gap-4 items-center">
                  {/* Holiday Type Segmented Selector */}
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5">Holiday Type</label>
                    <div className="grid grid-cols-4 gap-1 p-1 bg-slate-100 rounded-xl border border-slate-200 text-xs font-semibold">
                      {(["ALL", "BANK", "PUBLIC", "MERCANTILE"] as const).map((t) => (
                        <button
                          key={t}
                          type="button"
                          onClick={() => setImportType(t)}
                          className={`py-1.5 text-center rounded-lg transition-all capitalize ${
                            importType === t
                              ? "bg-white text-blue-600 shadow-sm font-bold"
                              : "text-slate-600 hover:text-slate-900"
                          }`}
                        >
                          {t === "ALL" ? "All" : t.toLowerCase()}
                        </button>
                      ))}
                    </div>
                  </div>

                  {/* Source Mode Toggle */}
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5">Source</label>
                    <div className="grid grid-cols-2 gap-1 p-1 bg-slate-100 rounded-xl border border-slate-200 text-xs font-semibold">
                      <button
                        type="button"
                        onClick={() => setImportSource("ONLINE")}
                        className={`flex items-center justify-center gap-1.5 py-1.5 rounded-lg transition-all ${
                          importSource === "ONLINE"
                            ? "bg-white text-blue-600 shadow-sm font-bold"
                            : "text-slate-600 hover:text-slate-900"
                        }`}
                      >
                        <Globe className="w-3.5 h-3.5" />
                        <span>Online</span>
                      </button>

                      <button
                        type="button"
                        onClick={() => setImportSource("FILE")}
                        className={`flex items-center justify-center gap-1.5 py-1.5 rounded-lg transition-all ${
                          importSource === "FILE"
                            ? "bg-white text-blue-600 shadow-sm font-bold"
                            : "text-slate-600 hover:text-slate-900"
                        }`}
                      >
                        <FileUp className="w-3.5 h-3.5" />
                        <span>CSV/JSON file</span>
                      </button>
                    </div>
                  </div>

                  {/* Action Button: Show Holidays */}
                  <div className="flex items-end justify-end pt-1">
                    <button
                      type="button"
                      onClick={handleShowHolidays}
                      disabled={showLoading || previewLoading || confirmingImport}
                      className="w-full flex items-center justify-center gap-2 px-6 py-2.5 bg-blue-600 hover:bg-blue-700 text-white rounded-xl text-xs font-bold shadow-md shadow-blue-500/20 transition-all disabled:opacity-50"
                    >
                      <DownloadCloud className={`w-4 h-4 ${showLoading ? "animate-bounce" : ""}`} />
                      <span>{showLoading ? "Retrieving..." : `Show Sri Lankan Holidays (${importYear})`}</span>
                    </button>
                  </div>
                </div>

                {/* File Upload Auxiliary Inputs (when FILE mode is active) */}
                {importSource === "FILE" && (
                  <div className="pt-3 border-t border-slate-100 flex flex-col sm:flex-row items-center justify-between gap-3 bg-slate-50/50 p-3 rounded-xl border border-slate-200">
                    <div className="flex items-center gap-3 w-full sm:w-auto">
                      <input
                        ref={fileInputRef}
                        type="file"
                        accept=".csv,.json"
                        onChange={(e) => setImportFile(e.target.files?.[0] || null)}
                        className="text-xs text-slate-600 file:mr-3 file:py-1.5 file:px-3 file:rounded-lg file:border-0 file:text-xs file:font-semibold file:bg-blue-50 file:text-blue-700 hover:file:bg-blue-100"
                      />
                      {importFile && (
                        <span className="text-xs font-semibold text-slate-700">{importFile.name}</span>
                      )}
                    </div>

                    <div className="flex items-center gap-2">
                      <button
                        type="button"
                        onClick={handleDownloadSampleCsv}
                        className="flex items-center gap-1.5 px-3 py-1.5 text-xs text-slate-600 hover:text-blue-600 hover:bg-blue-50 rounded-lg border border-slate-200 transition-colors"
                      >
                        <FileSpreadsheet className="w-3.5 h-3.5" />
                        <span>Sample CSV</span>
                      </button>
                      <button
                        type="button"
                        onClick={handleDownloadSampleJson}
                        className="flex items-center gap-1.5 px-3 py-1.5 text-xs text-slate-600 hover:text-blue-600 hover:bg-blue-50 rounded-lg border border-slate-200 transition-colors"
                      >
                        <FileCode className="w-3.5 h-3.5" />
                        <span>Sample JSON</span>
                      </button>
                    </div>
                  </div>
                )}
              </div>

              {/* Error Alert Banner */}
              {importError && (
                <div className="p-4 rounded-2xl bg-red-50 border border-red-200 flex items-start gap-3 shadow-sm animate-fade-in">
                  <AlertCircle className="w-5 h-5 text-red-600 shrink-0 mt-0.5" />
                  <div className="flex-1">
                    <h4 className="text-sm font-semibold text-red-900">Retrieval Warning</h4>
                    <p className="text-xs text-red-800 mt-1">{importError}</p>
                  </div>
                  <button
                    type="button"
                    onClick={() => setImportError(null)}
                    className="text-red-400 hover:text-red-600 p-1"
                  >
                    <X className="w-4 h-4" />
                  </button>
                </div>
              )}

              {/* Source Information & Metadata Banner */}
              {sourceMeta && (
                <div className="space-y-3">
                  {/* Induwara Fallback Warning Alert */}
                  {sourceMeta.isFallback && (
                    <div className="p-4 rounded-2xl bg-amber-50 border border-amber-200 flex items-start gap-3 shadow-sm animate-fade-in">
                      <AlertTriangle className="w-5 h-5 text-amber-600 shrink-0 mt-0.5" />
                      <div className="flex-1 text-xs text-amber-900">
                        <h4 className="font-bold">Official CBSL Scraper Unavailable — Fallback Activated</h4>
                        <p className="mt-1">
                          Official CBSL retrieval was unavailable. These results were obtained from the configured gazetted-holiday fallback source. Review the preview before importing.
                        </p>
                      </div>
                    </div>
                  )}

                  {/* Source Metadata Header Card */}
                  <div className="bg-white p-4 rounded-2xl border border-slate-200 shadow-sm flex flex-col md:flex-row items-start md:items-center justify-between gap-3 text-xs">
                    <div className="flex items-center gap-3 flex-wrap">
                      <div className="flex items-center gap-1.5 font-bold text-slate-900">
                        <Globe className="w-4 h-4 text-blue-600" />
                        <span>Source:</span>
                        <span className="text-blue-700 bg-blue-50 px-2 py-0.5 rounded-md border border-blue-200">
                          {sourceMeta.sourceName}
                        </span>
                      </div>

                      {sourceMeta.sourceUrl && (
                        <a
                          href={sourceMeta.sourceUrl}
                          target="_blank"
                          rel="noreferrer"
                          className="flex items-center gap-1 text-slate-500 hover:text-blue-600 underline"
                        >
                          <span>{sourceMeta.sourceUrl}</span>
                          <ExternalLink className="w-3 h-3" />
                        </a>
                      )}

                      {sourceMeta.lastVerified && (
                        <span className="text-slate-500 bg-slate-50 px-2 py-0.5 rounded border border-slate-200">
                          Last Verified: <strong>{sourceMeta.lastVerified}</strong>
                        </span>
                      )}
                    </div>

                    <div className="flex items-center gap-3">
                      <span className="text-slate-500">
                        Total in source: <strong>{sourceMeta.totalInSource}</strong>
                      </span>

                      {sourceMeta.attempts.length > 0 && (
                        <button
                          type="button"
                          onClick={() => setShowAttemptsTrace((prev) => !prev)}
                          className="text-blue-600 hover:underline text-[11px] font-semibold"
                        >
                          {showAttemptsTrace ? "Hide connection log" : "View connection log"}
                        </button>
                      )}
                    </div>
                  </div>

                  {/* Connection Log Trace */}
                  {showAttemptsTrace && sourceMeta.attempts.length > 0 && (
                    <div className="bg-slate-900 text-slate-200 p-3 rounded-xl text-[11px] font-mono space-y-1">
                      <div className="font-bold text-slate-400 mb-1">Server Source Connection Attempts:</div>
                      {sourceMeta.attempts.map((att, idx) => (
                        <div key={`attempt-${att.source || "src"}-${idx}`} className="flex items-center gap-2">
                          <span className={att.success ? "text-emerald-400" : "text-amber-400"}>
                            [{att.source}] {att.success ? "SUCCESS" : "FAILED"}
                          </span>
                          <span className="text-slate-400">({att.statusCode || "-"})</span>
                          <span className="truncate">{att.url}</span>
                          <span className="text-slate-500">— {att.message}</span>
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              )}

              {/* ============================================================ */}
              {/* RETRIEVED ONLINE HOLIDAYS SELECTION GRID                     */}
              {/* ============================================================ */}
              {onlineHolidays.length > 0 && !previewBatch && (
                <div className="bg-white rounded-2xl border border-slate-200 shadow-sm overflow-hidden animate-fade-in">
                  <div className="p-4 bg-slate-50/80 border-b border-slate-200 flex flex-col sm:flex-row items-center justify-between gap-3">
                    <div className="flex items-center gap-2">
                      <span className="text-xs font-bold text-slate-800">
                        Retrieved Holidays for {importYear}
                      </span>
                      <span className="text-xs text-slate-500">
                        ({onlineHolidays.length} matching {importType.toLowerCase()} filter)
                      </span>
                    </div>

                    <div className="flex items-center gap-2">
                      <button
                        type="button"
                        onClick={() => handleToggleSelectAll(true)}
                        className="px-2.5 py-1 text-xs font-semibold text-blue-600 hover:bg-blue-50 rounded-lg transition-colors border border-blue-200"
                      >
                        Select All Eligible
                      </button>
                      <button
                        type="button"
                        onClick={() => handleToggleSelectAll(false)}
                        className="px-2.5 py-1 text-xs font-semibold text-slate-600 hover:bg-slate-100 rounded-lg transition-colors border border-slate-200"
                      >
                        Deselect All
                      </button>
                    </div>
                  </div>

                  <div className="overflow-x-auto max-h-[500px]">
                    <table className="w-full text-left text-xs text-slate-600">
                      <thead className="bg-slate-50 text-[11px] font-bold uppercase tracking-wider text-slate-500 border-b border-slate-200 sticky top-0 z-10">
                        <tr>
                          <th className="py-3 px-3 w-10 text-center">
                            <input
                              type="checkbox"
                              checked={
                                onlineHolidays.length > 0 &&
                                onlineHolidays.every(
                                  (h) => !h.canImport || selectedKeys.has(h.externalKey)
                                )
                              }
                              onChange={(e) => handleToggleSelectAll(e.target.checked)}
                              className="rounded text-blue-600 focus:ring-blue-500"
                            />
                          </th>
                          <th className="py-3 px-3">Date & Day</th>
                          <th className="py-3 px-3">Holiday Name</th>
                          <th className="py-3 px-3">Classifications</th>
                          <th className="py-3 px-3">Calendar Status</th>
                          <th className="py-3 px-3">Database Match / Comparison</th>
                          <th className="py-3 px-3">Status Reason</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100">
                        {onlineHolidays.map((h) => {
                          const isEligible = h.canImport && h.status !== "EXACT_MATCH" && h.status !== "INVALID";
                          const isSelected = selectedKeys.has(h.externalKey);
                          const isHighlighted = highlightedCandidateDate === h.holidayDate;

                          return (
                            <tr
                              key={h.externalKey}
                              id={`preview-row-${h.holidayDate}`}
                              className={`transition-colors ${
                                isHighlighted
                                  ? "ring-2 ring-blue-500 bg-blue-100/70 shadow-sm font-semibold transition-all duration-300"
                                  : isSelected
                                  ? "bg-blue-50/25"
                                  : "hover:bg-slate-50/50"
                              } ${!isEligible ? "opacity-75 bg-slate-50/30" : ""}`}
                            >
                              {/* Checkbox */}
                              <td className="py-3 px-3 text-center">
                                <input
                                  type="checkbox"
                                  checked={isSelected}
                                  disabled={!isEligible}
                                  onChange={() => handleToggleRowSelection(h.externalKey)}
                                  className="rounded text-blue-600 focus:ring-blue-500 disabled:opacity-40"
                                />
                              </td>

                              {/* Date & Day */}
                              <td className="py-3 px-3 font-semibold text-slate-900 whitespace-nowrap">
                                <div>{formatDateDisplay(h.holidayDate)}</div>
                                {isWeeklyHoliday(h.holidayDate) && (
                                  <span className="inline-block mt-0.5 px-1.5 py-0.5 rounded text-[9px] font-semibold bg-slate-200 text-slate-700">
                                    Weekly holiday ({h.dayName})
                                  </span>
                                )}
                              </td>

                              {/* Name */}
                              <td className="py-3 px-3">
                                <span className="font-semibold text-slate-900">{h.holidayName}</span>
                              </td>

                              {/* Badges B/P/M */}
                              <td className="py-3 px-3 whitespace-nowrap">
                                <div className="flex items-center gap-1">
                                  {h.isBankHoliday && (
                                    <span className="px-1.5 py-0.5 text-[9px] font-bold bg-blue-100 text-blue-800 rounded">
                                      Bank
                                    </span>
                                  )}
                                  {h.isPublicHoliday && (
                                    <span className="px-1.5 py-0.5 text-[9px] font-bold bg-emerald-100 text-emerald-800 rounded">
                                      Public
                                    </span>
                                  )}
                                  {h.isMercantileHoliday && (
                                    <span className="px-1.5 py-0.5 text-[9px] font-bold bg-amber-100 text-amber-800 rounded">
                                      Mercantile
                                    </span>
                                  )}
                                </div>
                              </td>

                              {/* Status Badge */}
                              <td className="py-3 px-3 whitespace-nowrap">
                                {h.status === "NEW" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-emerald-100 text-emerald-800 rounded-full">
                                    New
                                  </span>
                                )}
                                {h.status === "EXACT_MATCH" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-slate-100 text-slate-700 rounded-full">
                                    Exact Match
                                  </span>
                                )}
                                {h.status === "UPDATE_AVAILABLE" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-amber-100 text-amber-800 rounded-full">
                                    Update Avail.
                                  </span>
                                )}
                                {h.status === "MERGE_REQUIRED" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-purple-100 text-purple-800 rounded-full">
                                    Merge Required
                                  </span>
                                )}
                                {h.status === "MANUAL_CONFLICT" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-rose-100 text-rose-800 rounded-full">
                                    Manual Conflict
                                  </span>
                                )}
                                {h.status === "DATE_CONFLICT" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-rose-100 text-rose-800 rounded-full">
                                    Date Conflict
                                  </span>
                                )}
                                {h.status === "WEEKEND_INFORMATIONAL" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-slate-100 text-slate-600 rounded-full">
                                    Weekend
                                  </span>
                                )}
                              </td>

                              {/* Existing Match */}
                              <td className="py-3 px-3 text-[11px]">
                                {h.existingHolidayName ? (
                                  <div>
                                    <span className="font-semibold text-slate-800">{h.existingHolidayName}</span>
                                    <span className="text-slate-400 ml-1">({h.existingHolidayType})</span>
                                    {h.existingIsManuallyModified && (
                                      <span className="ml-1.5 px-1 py-0.2 text-[9px] bg-amber-100 text-amber-800 rounded">
                                        Customized
                                      </span>
                                    )}
                                  </div>
                                ) : (
                                  <span className="text-slate-400">None (New)</span>
                                )}
                              </td>

                              {/* Status Reason */}
                              <td className="py-3 px-3 text-[11px] text-slate-500">
                                {h.statusReason || "-"}
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>

                  {/* Bottom Action Bar for Selection Grid */}
                  <div className="p-4 bg-slate-50/80 border-t border-slate-200 flex flex-col sm:flex-row items-center justify-between gap-3">
                    <div className="text-xs text-slate-600">
                      Selected: <strong>{eligibleSelectedCount}</strong> eligible holidays ready for preview staging.
                    </div>

                    <div className="flex items-center gap-3">
                      <button
                        type="button"
                        onClick={() => {
                          setOnlineHolidays([]);
                          setSourceMeta(null);
                        }}
                        className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-200 bg-slate-100 rounded-xl transition-colors"
                      >
                        Clear Results
                      </button>

                      <button
                        type="button"
                        onClick={handlePreviewSelected}
                        disabled={previewLoading || eligibleSelectedCount === 0}
                        className="flex items-center gap-2 px-6 py-2.5 bg-blue-600 hover:bg-blue-700 text-white rounded-xl text-xs font-bold shadow-md shadow-blue-500/20 transition-all disabled:opacity-50"
                      >
                        <ArrowRight className="w-4 h-4" />
                        <span>{previewLoading ? "Generating Preview..." : "Preview Selected Holidays"}</span>
                      </button>
                    </div>
                  </div>
                </div>
              )}

              {/* ============================================================ */}
              {/* STAGED PREVIEW SECTION & CONFIRMATION                        */}
              {/* ============================================================ */}
              {previewBatch && previewItems.length > 0 && (
                <div className="space-y-6 animate-fade-in">
                  {/* Summary Metric Cards for Batch */}
                  <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-3">
                    <div className="bg-white p-3.5 rounded-xl border border-slate-200 shadow-sm">
                      <p className="text-[11px] font-semibold text-slate-500 uppercase">New Records</p>
                      <h4 className="text-xl font-bold text-emerald-600 mt-1">{previewBatch.newCount}</h4>
                      <p className="text-[10px] text-slate-400 mt-0.5">Ready to insert</p>
                    </div>

                    <div className="bg-white p-3.5 rounded-xl border border-slate-200 shadow-sm">
                      <p className="text-[11px] font-semibold text-slate-500 uppercase">Exact Matches</p>
                      <h4 className="text-xl font-bold text-slate-700 mt-1">{previewBatch.exactMatchCount}</h4>
                      <p className="text-[10px] text-slate-400 mt-0.5">Already active in DB</p>
                    </div>

                    <div className="bg-white p-3.5 rounded-xl border border-slate-200 shadow-sm">
                      <p className="text-[11px] font-semibold text-slate-500 uppercase">Updates Avail.</p>
                      <h4 className="text-xl font-bold text-amber-600 mt-1">{previewBatch.updateCount}</h4>
                      <p className="text-[10px] text-slate-400 mt-0.5">Name/flags modified</p>
                    </div>

                    <div className="bg-white p-3.5 rounded-xl border border-slate-200 shadow-sm">
                      <p className="text-[11px] font-semibold text-slate-500 uppercase">Merges Required</p>
                      <h4 className="text-xl font-bold text-purple-700 mt-1">{previewBatch.mergedCount}</h4>
                      <p className="text-[10px] text-slate-400 mt-0.5">Multiple on same date</p>
                    </div>

                    <div className="bg-white p-3.5 rounded-xl border border-slate-200 shadow-sm">
                      <p className="text-[11px] font-semibold text-slate-500 uppercase">Weekend (Info)</p>
                      <h4 className="text-xl font-bold text-slate-600 mt-1">{previewBatch.weekendCount}</h4>
                      <p className="text-[10px] text-slate-400 mt-0.5">Saturday/Sunday</p>
                    </div>

                    <div className="bg-white p-3.5 rounded-xl border border-slate-200 shadow-sm">
                      <p className="text-[11px] font-semibold text-slate-500 uppercase">Conflicts</p>
                      <h4 className="text-xl font-bold text-rose-600 mt-1">{previewBatch.conflictCount}</h4>
                      <p className="text-[10px] text-slate-400 mt-0.5">Manual / Recurring</p>
                    </div>
                  </div>

                  {/* Preview Items Table with Action Overrides */}
                  <div className="bg-white rounded-2xl border border-slate-200 shadow-sm overflow-hidden">
                    <div className="p-4 bg-slate-50/80 border-b border-slate-200 flex flex-col sm:flex-row items-center justify-between gap-3">
                      <div className="flex items-center gap-2">
                        <span className="text-xs font-bold text-slate-700">
                          Staged Batch Preview: <code className="text-blue-600">{previewBatch.batchCode}</code>
                        </span>
                        <span className="px-2 py-0.5 text-[10px] font-bold bg-blue-100 text-blue-800 rounded-full">
                          {previewBatch.sourceMode}
                        </span>
                      </div>

                      <div className="flex items-center gap-2">
                        <span className="text-xs text-slate-500">
                          Review action overrides before committing changes to operational calendar
                        </span>
                      </div>
                    </div>

                    <div className="overflow-x-auto max-h-[500px]">
                      <table className="w-full text-left text-xs text-slate-600">
                        <thead className="bg-slate-50 text-[11px] font-bold uppercase tracking-wider text-slate-500 border-b border-slate-200 sticky top-0 z-10">
                          <tr>
                            <th className="py-3 px-3 w-10 text-center">Import</th>
                            <th className="py-3 px-3">Date</th>
                            <th className="py-3 px-3">Holiday Name</th>
                            <th className="py-3 px-3">Class</th>
                            <th className="py-3 px-3">Status</th>
                            <th className="py-3 px-3">Existing DB Record</th>
                            <th className="py-3 px-3">Action Override</th>
                            <th className="py-3 px-3">Reason</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-slate-100">
                          {previewItems.map((item,i) => {
                            const isHighlighted = !!item.normalizedDate && highlightedCandidateDate === item.normalizedDate;

                            return (
                              <tr
                                key={i}
                                id={item.normalizedDate ? `preview-row-${item.normalizedDate}` : undefined}
                                className={`transition-colors ${
                                  isHighlighted
                                    ? "ring-2 ring-blue-500 bg-blue-100/70 shadow-sm font-semibold transition-all duration-300"
                                    : item.isSelected
                                    ? "bg-blue-50/20"
                                    : "hover:bg-slate-50/50"
                                } ${item.itemStatus === "INVALID" ? "opacity-60 bg-red-50/20" : ""}`}
                              >
                              <td className="py-3 px-3 text-center">
                                <input
                                  type="checkbox"
                                  checked={Boolean(item.isSelected)}
                                  disabled={item.itemStatus === "INVALID"}
                                  onChange={() => handleTogglePreviewItemSelection(item.itemId)}
                                  className="rounded text-blue-600 focus:ring-blue-500 disabled:opacity-40"
                                />
                              </td>

                              <td className="py-3 px-3 font-semibold text-slate-900 whitespace-nowrap">
                                <div>{item.normalizedDate ? formatDateDisplay(item.normalizedDate) : item.rawDate}</div>
                                {item.normalizedDate && isWeeklyHoliday(item.normalizedDate) && (
                                  <span className="inline-block mt-0.5 px-1.5 py-0.5 rounded text-[9px] font-semibold bg-slate-200 text-slate-700">
                                    Weekly holiday ({item.dayOfWeekName})
                                  </span>
                                )}
                              </td>

                              <td className="py-3 px-3">
                                <span className="font-semibold text-slate-900">{item.normalizedHolidayName}</span>
                              </td>

                              <td className="py-3 px-3 whitespace-nowrap">
                                <div className="flex items-center gap-1">
                                  {item.isBankHoliday && (
                                    <span className="px-1.5 py-0.5 text-[9px] font-bold bg-blue-100 text-blue-800 rounded">
                                      B
                                    </span>
                                  )}
                                  {item.isPublicHoliday && (
                                    <span className="px-1.5 py-0.5 text-[9px] font-bold bg-emerald-100 text-emerald-800 rounded">
                                      P
                                    </span>
                                  )}
                                  {item.isMercantileHoliday && (
                                    <span className="px-1.5 py-0.5 text-[9px] font-bold bg-amber-100 text-amber-800 rounded">
                                      M
                                    </span>
                                  )}
                                </div>
                              </td>

                              <td className="py-3 px-3 whitespace-nowrap">
                                {item.itemStatus === "NEW" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-emerald-100 text-emerald-800 rounded-full">
                                    New
                                  </span>
                                )}
                                {item.itemStatus === "EXACT_MATCH" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-slate-100 text-slate-700 rounded-full">
                                    Exact Match
                                  </span>
                                )}
                                {item.itemStatus === "UPDATE_AVAILABLE" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-amber-100 text-amber-800 rounded-full">
                                    Update Avail.
                                  </span>
                                )}
                                {item.itemStatus === "MERGE_REQUIRED" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-purple-100 text-purple-800 rounded-full">
                                    Merge Req.
                                  </span>
                                )}
                                {item.itemStatus === "MANUAL_CONFLICT" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-rose-100 text-rose-800 rounded-full">
                                    Manual Conflict
                                  </span>
                                )}
                                {item.itemStatus === "DATE_CONFLICT" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-rose-100 text-rose-800 rounded-full">
                                    Date Conflict
                                  </span>
                                )}
                                {item.itemStatus === "WEEKEND_INFORMATIONAL" && (
                                  <span className="px-2 py-0.5 text-[10px] font-bold bg-slate-100 text-slate-600 rounded-full">
                                    Weekend
                                  </span>
                                )}
                              </td>

                              <td className="py-3 px-3">
                                {item.existingHolidayName ? (
                                  <div className="text-[11px]">
                                    <span className="font-semibold text-slate-800">{item.existingHolidayName}</span>
                                    <span className="text-slate-400 ml-1">({item.existingHolidayType})</span>
                                    {item.existingIsManuallyModified && (
                                      <span className="ml-1.5 px-1 py-0.2 text-[9px] bg-amber-100 text-amber-800 rounded">
                                        Customized
                                      </span>
                                    )}
                                  </div>
                                ) : (
                                  <span className="text-slate-400 text-[11px]">None (New Date)</span>
                                )}
                              </td>

                              <td className="py-3 px-3 whitespace-nowrap">
                                <select
                                  value={item.selectedAction}
                                  onChange={(e) =>
                                    handleItemActionChange(
                                      item.itemId,
                                      e.target.value as "IMPORT" | "SKIP" | "OVERWRITE" | "MERGE"
                                    )
                                  }
                                  disabled={item.itemStatus === "INVALID"}
                                  className="px-2 py-1 text-xs border border-slate-300 rounded-lg bg-white focus:ring-1 focus:ring-blue-500 disabled:opacity-50"
                                >
                                  <option value="IMPORT">Import</option>
                                  <option value="OVERWRITE">Overwrite</option>
                                  <option value="MERGE">Merge</option>
                                  <option value="SKIP">Skip</option>
                                </select>
                              </td>

                              <td className="py-3 px-3 text-[11px] text-slate-500">
                                {item.statusReason || "-"}
                              </td>
                            </tr>
                          );
                        })}
                        </tbody>
                      </table>
                    </div>

                    {/* Bottom Action Bar for Staged Preview */}
                    <div className="p-4 bg-slate-50/80 border-t border-slate-200 flex flex-col sm:flex-row items-center justify-between gap-3">
                      <div className="text-xs text-slate-600">
                        Selected:{" "}
                        <strong>
                          {previewItems.filter((i) => i.isSelected && i.selectedAction !== "SKIP").length}
                        </strong>{" "}
                        of {previewItems.length} records to commit into the live operational calendar.
                      </div>

                      <div className="flex items-center gap-3">
                        <button
                          type="button"
                          onClick={() => {
                            setPreviewBatch(null);
                            setPreviewItems([]);
                          }}
                          disabled={confirmingImport}
                          className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-200 bg-slate-100 rounded-xl transition-colors"
                        >
                          Back to Selection
                        </button>

                        <button
                          type="button"
                          onClick={handleConfirmImport}
                          disabled={
                            confirmingImport ||
                            previewItems.filter((i) => i.isSelected && i.selectedAction !== "SKIP").length === 0
                          }
                          className="flex items-center gap-2 px-6 py-2.5 bg-emerald-600 hover:bg-emerald-700 text-white rounded-xl text-xs font-bold shadow-md shadow-emerald-500/20 transition-all disabled:opacity-50"
                        >
                          <Check className="w-4 h-4" />
                          <span>{confirmingImport ? "Confirming..." : "Confirm Import"}</span>
                        </button>
                      </div>
                    </div>
                  </div>
                </div>
              )}

              {/* ============================================================ */}
              {/* IMPORT HISTORY & SYNCHRONIZATION BATCHES SECTION             */}
              {/* ============================================================ */}
              <div className="bg-white rounded-2xl border border-slate-200 shadow-sm overflow-hidden">
                <div className="p-4 bg-slate-50/80 border-b border-slate-200 flex items-center justify-between">
                  <div className="flex items-center gap-2">
                    <History className="w-4 h-4 text-slate-600" />
                    <h3 className="text-sm font-bold text-slate-900">Synchronization & Import History</h3>
                  </div>
                  <span className="text-xs text-slate-500">Last 50 batch executions</span>
                </div>

                <div className="overflow-x-auto">
                  <table className="w-full text-left text-xs text-slate-600">
                    <thead className="bg-slate-50 text-[11px] font-bold uppercase tracking-wider text-slate-500 border-b border-slate-200">
                      <tr>
                        <th className="py-3 px-4">Batch Code</th>
                        <th className="py-3 px-4">Year</th>
                        <th className="py-3 px-4">Source</th>
                        <th className="py-3 px-4">Status</th>
                        <th className="py-3 px-4">Summary</th>
                        <th className="py-3 px-4">Executed By & Date</th>
                        <th className="py-3 px-4 text-right">Details</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {historyLoading ? (
                        <tr>
                          <td colSpan={7} className="py-8 text-center text-slate-400">
                            <RefreshCw className="w-5 h-5 animate-spin mx-auto mb-1 text-blue-500" />
                            Loading past synchronization batches...
                          </td>
                        </tr>
                      ) : historyBatches.length === 0 ? (
                        <tr>
                          <td colSpan={7} className="py-8 text-center text-slate-400">
                            No synchronization batches have been executed yet.
                          </td>
                        </tr>
                      ) : (
                        historyBatches.map((b) => (
                          <tr key={b.batchId} className="hover:bg-slate-50/70 transition-colors">
                            <td className="py-3 px-4 font-mono font-semibold text-slate-800">
                              {b.batchCode}
                            </td>
                            <td className="py-3 px-4 font-bold text-slate-900">{b.sourceYear}</td>
                            <td className="py-3 px-4">
                              <span className="px-2 py-0.5 rounded text-[10px] font-bold bg-slate-100 text-slate-700 border border-slate-200">
                                {b.sourceMode}
                              </span>
                            </td>
                            <td className="py-3 px-4">
                              <span
                                className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                                  b.status === "CONFIRMED"
                                    ? "bg-emerald-100 text-emerald-800"
                                    : b.status === "PREVIEWED"
                                    ? "bg-blue-100 text-blue-800"
                                    : "bg-slate-100 text-slate-700"
                                }`}
                              >
                                {b.status}
                              </span>
                            </td>
                            <td className="py-3 px-4 text-[11px]">
                              {b.status === "CONFIRMED" ? (
                                <span>
                                  Inserted: <strong>{b.insertedCount}</strong>, Updated:{" "}
                                  <strong>{b.updatedCount}</strong>, Merged: <strong>{b.mergedCount}</strong>,
                                  Skipped: <strong>{b.skippedCount}</strong>
                                </span>
                              ) : (
                                <span>
                                  Total: <strong>{b.totalCount}</strong>, New: <strong>{b.newCount}</strong>,
                                  Exact: <strong>{b.exactMatchCount}</strong>
                                </span>
                              )}
                            </td>
                            <td className="py-3 px-4 whitespace-nowrap text-[11px]">
                              <div>{b.confirmedBy || b.createdBy}</div>
                              <div className="text-slate-400">
                                {formatDisplayDateTime(b.confirmedDate || b.createdDate)}
                              </div>
                            </td>
                            <td className="py-3 px-4 text-right">
                              <button
                                type="button"
                                onClick={() => handleViewHistoryDetails(b)}
                                className="px-3 py-1 text-xs font-semibold text-blue-600 hover:bg-blue-50 border border-blue-200 rounded-lg transition-colors"
                              >
                                View Items
                              </button>
                            </td>
                          </tr>
                        ))
                      )}
                    </tbody>
                  </table>
                </div>
              </div>
            </div>
          )}
            </div>
          </div>
        </div>

        {/* ================================================================ */}
        {/* MODAL: ADD / EDIT HOLIDAY                                        */}
        {/* ================================================================ */}
        {isModalOpen && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/50 backdrop-blur-sm animate-fade-in">
            <div className="bg-white rounded-2xl max-w-lg w-full shadow-2xl border border-slate-200 overflow-hidden">
              <div className="p-5 border-b border-slate-100 flex items-center justify-between bg-slate-50/50">
                <div className="flex items-center gap-2.5">
                  <div className="w-9 h-9 rounded-xl bg-blue-50 text-blue-600 flex items-center justify-center">
                    <CalendarDays className="w-5 h-5" />
                  </div>
                  <div>
                    <h3 className="text-base font-bold text-slate-900">
                      {formData.action === "I" ? "Add New Holiday" : "Edit Holiday"}
                    </h3>
                    <p className="text-xs text-slate-500">
                      Configure organizational holiday and leave working-day impact
                    </p>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setIsModalOpen(false)}
                  className="text-slate-400 hover:text-slate-600 p-1 rounded-lg"
                >
                  <X className="w-5 h-5" />
                </button>
              </div>

              <form onSubmit={handleSubmitForm} className="p-6 space-y-4 max-h-[80vh] overflow-y-auto">
                {formError && (
                  <div className="p-3 bg-red-50 border border-red-200 rounded-xl flex items-center gap-2 text-xs text-red-700">
                    <AlertCircle className="w-4 h-4 text-red-600 shrink-0" />
                    <span>{formError}</span>
                  </div>
                )}

                {/* Source Warning Banner if editing a synchronized record */}
                {editingHoliday?.sourceType && editingHoliday.sourceType !== "MANUAL" && (
                  <div className="p-3.5 bg-blue-50 border border-blue-200 rounded-xl text-xs space-y-1.5 text-blue-900">
                    <div className="flex items-center gap-2 font-semibold">
                      <DownloadCloud className="w-4 h-4 text-blue-600 shrink-0" />
                      <span>{editingHoliday.sourceType} Synchronized Record</span>
                      {editingHoliday.isManuallyModified ? (
                        <span className="px-1.5 py-0.5 text-[9px] font-bold bg-amber-100 text-amber-800 rounded">
                          Customized
                        </span>
                      ) : (
                        <span className="px-1.5 py-0.5 text-[9px] font-bold bg-blue-100 text-blue-800 rounded">
                          Official Synchronized
                        </span>
                      )}
                    </div>
                    <div className="text-slate-600">
                      <span>Source Year: {editingHoliday.sourceYear || editingHoliday.applicableYear}</span>
                      {editingHoliday.lastImportedDate && (
                        <span className="ml-3">Last Sync: {formatDateDisplay(editingHoliday.lastImportedDate)}</span>
                      )}
                    </div>
                    <p className="text-[11px] text-blue-700">
                      Saving manual edits will preserve {editingHoliday.sourceType} source metadata and mark this record as Customized (<code>IsManuallyModified = 1</code>) to prevent automated overwrites.
                    </p>
                  </div>
                )}

                {/* Holiday Name */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Holiday Name <span className="text-red-500">*</span>
                  </label>
                  <input
                    type="text"
                    required
                    value={formData.holidayName}
                    onChange={(e) => setFormData({ ...formData, holidayName: e.target.value })}
                    placeholder="e.g. Sinhala & Tamil New Year Day"
                    className="w-full px-3 py-2 text-xs border border-slate-300 rounded-xl focus:ring-2 focus:ring-blue-500 bg-white"
                  />
                </div>

                {/* Holiday Date & Code */}
                <div className="grid grid-cols-2 gap-3">
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1">
                      Holiday Date <span className="text-red-500">*</span>
                    </label>
                    <input
                      type="date"
                      required
                      value={formData.holidayDate}
                      onChange={(e) => setFormData({ ...formData, holidayDate: e.target.value })}
                      className="w-full px-3 py-2 text-xs border border-slate-300 rounded-xl focus:ring-2 focus:ring-blue-500 bg-white"
                    />
                  </div>

                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1">
                      Holiday Code
                    </label>
                    <input
                      type="text"
                      value={formData.holidayCode}
                      onChange={(e) => setFormData({ ...formData, holidayCode: e.target.value })}
                      placeholder="e.g. HOL-2026-04-13"
                      className="w-full px-3 py-2 text-xs border border-slate-300 rounded-xl focus:ring-2 focus:ring-blue-500 bg-white"
                    />
                  </div>
                </div>

                {/* Holiday Type */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">
                    Holiday Type <span className="text-red-500">*</span>
                  </label>
                  <select
                    value={formData.holidayType}
                    onChange={(e) => setFormData({ ...formData, holidayType: e.target.value })}
                    className="w-full px-3 py-2 text-xs border border-slate-300 rounded-xl focus:ring-2 focus:ring-blue-500 bg-white"
                  >
                    <option value="PUBLIC">PUBLIC</option>
                    <option value="COMPANY">COMPANY</option>
                    <option value="MERCANTILE">MERCANTILE</option>
                    <option value="BANK">BANK</option>
                    <option value="OPTIONAL">OPTIONAL</option>
                  </select>
                </div>

                {/* B/P/M Classifications */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5">
                    Official Sri Lankan Classifications
                  </label>
                  <div className="grid grid-cols-3 gap-2 p-3 bg-slate-50 border border-slate-200 rounded-xl">
                    <label className="flex items-center gap-2 cursor-pointer text-xs font-medium text-slate-700">
                      <input
                        type="checkbox"
                        checked={Boolean(formData.isBankHoliday)}
                        onChange={(e) => setFormData({ ...formData, isBankHoliday: e.target.checked })}
                        className="rounded text-blue-600 focus:ring-blue-500"
                      />
                      <span>Bank (B)</span>
                    </label>

                    <label className="flex items-center gap-2 cursor-pointer text-xs font-medium text-slate-700">
                      <input
                        type="checkbox"
                        checked={Boolean(formData.isPublicHoliday)}
                        onChange={(e) => setFormData({ ...formData, isPublicHoliday: e.target.checked })}
                        className="rounded text-emerald-600 focus:ring-emerald-500"
                      />
                      <span>Public (P)</span>
                    </label>

                    <label className="flex items-center gap-2 cursor-pointer text-xs font-medium text-slate-700">
                      <input
                        type="checkbox"
                        checked={Boolean(formData.isMercantileHoliday)}
                        onChange={(e) => setFormData({ ...formData, isMercantileHoliday: e.target.checked })}
                        className="rounded text-amber-600 focus:ring-amber-500"
                      />
                      <span>Mercantile (M)</span>
                    </label>
                  </div>
                </div>

                {/* Duration & Period */}
                <div className="space-y-2 p-3 bg-slate-50 border border-slate-200 rounded-xl">
                  <div className="flex items-center justify-between">
                    <div>
                      <p className="text-xs font-semibold text-slate-800">Half-Day Holiday</p>
                      <p className="text-[11px] text-slate-500">Deducts 0.5 days during leave working-day calculation</p>
                    </div>
                    <input
                      type="checkbox"
                      checked={Boolean(formData.isHalfDay)}
                      onChange={(e) => setFormData({ ...formData, isHalfDay: e.target.checked })}
                      className="rounded text-blue-600 focus:ring-blue-500 h-4 w-4"
                    />
                  </div>

                  {formData.isHalfDay && (
                    <div className="pt-2 border-t border-slate-200">
                      <label className="block text-[11px] font-semibold text-slate-700 mb-1">
                        Half-Day Period
                      </label>
                      <div className="grid grid-cols-2 gap-2">
                        <label className="flex items-center gap-2 text-xs font-medium text-slate-700 cursor-pointer">
                          <input
                            type="radio"
                            name="halfDayPeriod"
                            value="FIRST_HALF"
                            checked={formData.halfDayPeriod === "FIRST_HALF"}
                            onChange={(e) => setFormData({ ...formData, halfDayPeriod: e.target.value })}
                            className="text-blue-600 focus:ring-blue-500"
                          />
                          <span>1st Half (Morning)</span>
                        </label>
                        <label className="flex items-center gap-2 text-xs font-medium text-slate-700 cursor-pointer">
                          <input
                            type="radio"
                            name="halfDayPeriod"
                            value="SECOND_HALF"
                            checked={formData.halfDayPeriod === "SECOND_HALF"}
                            onChange={(e) => setFormData({ ...formData, halfDayPeriod: e.target.value })}
                            className="text-blue-600 focus:ring-blue-500"
                          />
                          <span>2nd Half (Afternoon)</span>
                        </label>
                      </div>
                    </div>
                  )}
                </div>

                {/* Recurrence */}
                <div className="p-3 bg-slate-50 border border-slate-200 rounded-xl flex items-center justify-between">
                  <div>
                    <p className="text-xs font-semibold text-slate-800">Annual Recurrence</p>
                    <p className="text-[11px] text-slate-500">Repeats automatically every calendar year</p>
                  </div>
                  <input
                    type="checkbox"
                    checked={Boolean(formData.isRecurring)}
                    onChange={(e) => setFormData({ ...formData, isRecurring: e.target.checked })}
                    className="rounded text-blue-600 focus:ring-blue-500 h-4 w-4"
                  />
                </div>

                {/* Description */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1">Description</label>
                  <textarea
                    rows={2}
                    value={formData.description}
                    onChange={(e) => setFormData({ ...formData, description: e.target.value })}
                    placeholder="Optional notes or administrative details"
                    className="w-full px-3 py-2 text-xs border border-slate-300 rounded-xl focus:ring-2 focus:ring-blue-500 bg-white"
                  />
                </div>

                {/* Form Buttons */}
                <div className="pt-3 border-t border-slate-200 flex items-center justify-end gap-3">
                  <button
                    type="button"
                    onClick={() => setIsModalOpen(false)}
                    className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-100 rounded-xl transition-colors"
                  >
                    Cancel
                  </button>
                  <button
                    type="submit"
                    disabled={formSubmitting}
                    className="px-5 py-2 bg-blue-600 text-white rounded-xl text-xs font-bold hover:bg-blue-700 shadow-md shadow-blue-500/20 transition-all disabled:opacity-50"
                  >
                    {formSubmitting ? "Saving..." : formData.action === "I" ? "Create Holiday" : "Update Holiday"}
                  </button>
                </div>
              </form>
            </div>
          </div>
        )}

        {/* ================================================================ */}
        {/* MODAL: VIEW DETAILS                                              */}
        {/* ================================================================ */}
        {detailModalOpen && viewHoliday && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/50 backdrop-blur-sm animate-fade-in">
            <div className="bg-white rounded-2xl max-w-lg w-full shadow-2xl border border-slate-200 overflow-hidden">
              <div className="p-5 border-b border-slate-100 flex items-center justify-between bg-slate-50/50">
                <div className="flex items-center gap-2.5">
                  <div className="w-9 h-9 rounded-xl bg-blue-50 text-blue-600 flex items-center justify-center">
                    <Info className="w-5 h-5" />
                  </div>
                  <div>
                    <h3 className="text-base font-bold text-slate-900">{viewHoliday.holidayName}</h3>
                    <p className="text-xs text-slate-500">{formatDateDisplay(viewHoliday.holidayDate)}</p>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setDetailModalOpen(false)}
                  className="text-slate-400 hover:text-slate-600 p-1"
                >
                  <X className="w-5 h-5" />
                </button>
              </div>

              <div className="p-6 space-y-4 max-h-[80vh] overflow-y-auto text-xs text-slate-700">
                <div className="grid grid-cols-2 gap-3 p-3 bg-slate-50 rounded-xl border border-slate-200">
                  <div>
                    <span className="text-[10px] uppercase font-bold text-slate-400">Holiday Code</span>
                    <p className="font-mono font-semibold text-slate-900 mt-0.5">{viewHoliday.holidayCode || "-"}</p>
                  </div>
                  <div>
                    <span className="text-[10px] uppercase font-bold text-slate-400">Category Type</span>
                    <p className="font-semibold text-slate-900 mt-0.5">{viewHoliday.holidayType}</p>
                  </div>
                  <div>
                    <span className="text-[10px] uppercase font-bold text-slate-400">Duration</span>
                    <p className="font-semibold text-slate-900 mt-0.5">
                      {viewHoliday.isHalfDay ? `Half-Day (${viewHoliday.halfDayPeriod})` : "Full-Day"}
                    </p>
                  </div>
                  <div>
                    <span className="text-[10px] uppercase font-bold text-slate-400">Recurrence</span>
                    <p className="font-semibold text-slate-900 mt-0.5">
                      {viewHoliday.isRecurring ? "Annual Recurrence" : "One-Time"}
                    </p>
                  </div>
                </div>

                <div className="p-3 bg-slate-50 rounded-xl border border-slate-200">
                  <span className="text-[10px] uppercase font-bold text-slate-400">Classifications</span>
                  <div className="flex items-center gap-2 mt-1.5">
                    <span
                      className={`px-2 py-0.5 rounded text-[10px] font-bold ${
                        viewHoliday.isBankHoliday
                          ? "bg-blue-100 text-blue-800"
                          : "bg-slate-100 text-slate-400 line-through"
                      }`}
                    >
                      Bank Holiday
                    </span>
                    <span
                      className={`px-2 py-0.5 rounded text-[10px] font-bold ${
                        viewHoliday.isPublicHoliday
                          ? "bg-emerald-100 text-emerald-800"
                          : "bg-slate-100 text-slate-400 line-through"
                      }`}
                    >
                      Public Holiday
                    </span>
                    <span
                      className={`px-2 py-0.5 rounded text-[10px] font-bold ${
                        viewHoliday.isMercantileHoliday
                          ? "bg-amber-100 text-amber-800"
                          : "bg-slate-100 text-slate-400 line-through"
                      }`}
                    >
                      Mercantile Holiday
                    </span>
                  </div>
                </div>

                <div className="p-3 bg-blue-50/50 rounded-xl border border-blue-200 space-y-1">
                  <span className="text-[10px] uppercase font-bold text-blue-500">Source & Tracking</span>
                  <p className="text-slate-800">
                    Source: <strong>{viewHoliday.sourceType}</strong>
                    {viewHoliday.isManuallyModified && (
                      <span className="ml-2 px-1.5 py-0.2 rounded text-[9px] font-bold bg-amber-100 text-amber-800">
                        Customized
                      </span>
                    )}
                  </p>
                  {viewHoliday.externalKey && (
                    <p className="font-mono text-[10px] text-slate-500">Key: {viewHoliday.externalKey}</p>
                  )}
                  {viewHoliday.lastImportedDate && (
                    <p className="text-slate-600">Last Synced: {formatDateDisplay(viewHoliday.lastImportedDate)}</p>
                  )}
                </div>

                <div className="p-3 bg-slate-50 rounded-xl border border-slate-200 space-y-1 text-slate-500 text-[11px]">
                  <p>
                    Created: {formatDisplayDateTime(viewHoliday.createdDate, { fallback: "-" })} by{" "}
                    <strong>{viewHoliday.createdBy || "System"}</strong>
                  </p>
                  {viewHoliday.updatedDate && (
                    <p>
                      Last Updated: {formatDisplayDateTime(viewHoliday.updatedDate)} by{" "}
                      <strong>{viewHoliday.updatedBy || "System"}</strong>
                    </p>
                  )}
                </div>
              </div>

              <div className="p-4 bg-slate-50/80 border-t border-slate-200 text-right">
                <button
                  type="button"
                  onClick={() => setDetailModalOpen(false)}
                  className="px-4 py-2 bg-slate-200 hover:bg-slate-300 text-slate-700 rounded-xl text-xs font-semibold transition-colors"
                >
                  Close
                </button>
              </div>
            </div>
          </div>
        )}

        {/* ================================================================ */}
        {/* MODAL: STATUS TOGGLE CONFIRMATION                                */}
        {/* ================================================================ */}
        {statusModalOpen && targetHoliday && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/50 backdrop-blur-sm animate-fade-in">
            <div className="bg-white rounded-2xl max-w-sm w-full shadow-2xl border border-slate-200 p-6 text-center">
              <div
                className={`w-12 h-12 rounded-2xl mx-auto flex items-center justify-center mb-3 ${
                  targetHoliday.isActive ? "bg-red-50 text-red-600" : "bg-emerald-50 text-emerald-600"
                }`}
              >
                <Power className="w-6 h-6" />
              </div>
              <h3 className="text-base font-bold text-slate-900">
                {targetHoliday.isActive ? "Deactivate Holiday?" : "Activate Holiday?"}
              </h3>
              <p className="text-xs text-slate-500 mt-1">
                Are you sure you want to {targetHoliday.isActive ? "deactivate" : "activate"}{" "}
                <strong>{targetHoliday.holidayName}</strong> on {formatDateDisplay(targetHoliday.holidayDate)}?
              </p>

              <div className="flex items-center gap-2 mt-6">
                <button
                  type="button"
                  onClick={() => setStatusModalOpen(false)}
                  className="flex-1 py-2 text-xs font-semibold text-slate-600 bg-slate-100 hover:bg-slate-200 rounded-xl transition-colors"
                >
                  Cancel
                </button>
                <button
                  type="button"
                  disabled={statusSubmitting}
                  onClick={handleConfirmStatusToggle}
                  className={`flex-1 py-2 text-xs font-bold text-white rounded-xl shadow-md transition-all ${
                    targetHoliday.isActive
                      ? "bg-red-600 hover:bg-red-700 shadow-red-500/20"
                      : "bg-emerald-600 hover:bg-emerald-700 shadow-emerald-500/20"
                  }`}
                >
                  {statusSubmitting ? "Updating..." : targetHoliday.isActive ? "Deactivate" : "Activate"}
                </button>
              </div>
            </div>
          </div>
        )}

        {/* ================================================================ */}
        {/* MODAL: BATCH DETAILS VIEWER                                      */}
        {/* ================================================================ */}
        {historyModalOpen && selectedHistoryBatch && (
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/50 backdrop-blur-sm animate-fade-in">
            <div className="bg-white rounded-2xl max-w-3xl w-full shadow-2xl border border-slate-200 overflow-hidden max-h-[85vh] flex flex-col">
              <div className="p-4 border-b border-slate-100 flex items-center justify-between bg-slate-50/50">
                <div>
                  <h3 className="text-base font-bold text-slate-900">
                    Import Batch: {selectedHistoryBatch.batchCode}
                  </h3>
                  <p className="text-xs text-slate-500">
                    Year {selectedHistoryBatch.sourceYear} • {selectedHistoryBatch.sourceMode} • Status:{" "}
                    <strong>{selectedHistoryBatch.status}</strong>
                  </p>
                </div>
                <button
                  type="button"
                  onClick={() => setHistoryModalOpen(false)}
                  className="text-slate-400 hover:text-slate-600 p-1"
                >
                  <X className="w-5 h-5" />
                </button>
              </div>

              <div className="p-4 flex-1 overflow-y-auto">
                {historyDetailsLoading ? (
                  <div className="py-12 text-center text-slate-400">
                    <RefreshCw className="w-6 h-6 animate-spin mx-auto mb-2 text-blue-500" />
                    Loading batch items...
                  </div>
                ) : (
                  <table className="w-full text-left text-xs text-slate-600">
                    <thead className="bg-slate-50 text-[11px] font-bold uppercase tracking-wider text-slate-500 border-b border-slate-200">
                      <tr>
                        <th className="py-2.5 px-3">Date</th>
                        <th className="py-2.5 px-3">Holiday Name</th>
                        <th className="py-2.5 px-3">Flags</th>
                        <th className="py-2.5 px-3">Initial Status</th>
                        <th className="py-2.5 px-3">Execution Result</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {selectedHistoryItems.map((itm) => (
                        <tr key={itm.itemId} className="hover:bg-slate-50/50">
                          <td className="py-2.5 px-3 whitespace-nowrap font-medium text-slate-800">
                            {itm.normalizedDate ? formatDateDisplay(itm.normalizedDate) : itm.rawDate}
                          </td>
                          <td className="py-2.5 px-3 font-semibold text-slate-900">
                            {itm.normalizedHolidayName}
                          </td>
                          <td className="py-2.5 px-3 whitespace-nowrap">
                            <div className="flex items-center gap-1">
                              {itm.isBankHoliday && <span className="px-1 text-[9px] bg-blue-100 text-blue-800 rounded">B</span>}
                              {itm.isPublicHoliday && <span className="px-1 text-[9px] bg-emerald-100 text-emerald-800 rounded">P</span>}
                              {itm.isMercantileHoliday && <span className="px-1 text-[9px] bg-amber-100 text-amber-800 rounded">M</span>}
                            </div>
                          </td>
                          <td className="py-2.5 px-3">
                            <span className="px-2 py-0.5 rounded text-[10px] font-bold bg-slate-100 text-slate-700">
                              {itm.itemStatus}
                            </span>
                          </td>
                          <td className="py-2.5 px-3 whitespace-nowrap">
                            <span
                              className={`px-2 py-0.5 rounded text-[10px] font-bold ${
                                itm.executionResult === "INSERTED"
                                  ? "bg-emerald-100 text-emerald-800"
                                  : itm.executionResult === "UPDATED"
                                  ? "bg-amber-100 text-amber-800"
                                  : itm.executionResult === "MERGED"
                                  ? "bg-purple-100 text-purple-800"
                                  : "bg-slate-100 text-slate-500"
                              }`}
                            >
                              {itm.executionResult || "PENDING"}
                            </span>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </div>

              <div className="p-3 bg-slate-50 border-t border-slate-200 text-right">
                <button
                  type="button"
                  onClick={() => setHistoryModalOpen(false)}
                  className="px-4 py-1.5 text-xs font-semibold bg-slate-200 hover:bg-slate-300 text-slate-700 rounded-lg transition-colors"
                >
                  Close
                </button>
              </div>
            </div>
          </div>
        )}
      </PageShell>
    </AuthGuardAccess>
  );
}

// Renders the holidays page interface and coordinates its data and user interactions.
export default function HolidaysPage() {
  return (
    <Suspense fallback={<div className="p-8 text-center text-slate-500">Loading Holiday Management...</div>}>
      <HolidaysPageContent />
    </Suspense>
  );
}
