// utils/leaveCancellationPreview.ts
// Computes accurate Leave Balance & Restoration Preview values matching dbo.ProcessLeaveCancellationDecision.

export interface LeaveBalanceSnapshot {
  totalEntitlement: number;
  usedDays: number;
  pendingDays: number;
  remainingDays: number;
}

export interface LeaveCancellationBalancePreview {
  status: "PENDING" | "APPROVED" | "REJECTED" | "OTHER";
  totalEntitlement: number;
  currentUsedDays: number;
  currentAvailableDays: number;
  restorableDays: number;
  projectedUsedDays: number;
  projectedAvailableDays: number;
  summaryText: string;
}

function clampNonNegative(n: number): number {
  return Number.isFinite(n) ? Math.max(0, n) : 0;
}

/**
 * Computes before-and-after leave balance restoration preview without exceeding Total Entitlement
 * or re-adding requested days onto an already-approved cancellation.
 */
export function computeLeaveCancellationBalancePreview(
  cancellationStatus: string | undefined | null,
  requestedDaysRaw: number,
  balance: LeaveBalanceSnapshot
): LeaveCancellationBalancePreview {
  const statusUpper = (cancellationStatus || "").trim().toUpperCase();
  const requestedDays = clampNonNegative(requestedDaysRaw);
  const totalEntitlement = clampNonNegative(balance.totalEntitlement);
  const currentUsedDays = clampNonNegative(balance.usedDays);
  const pendingDays = clampNonNegative(balance.pendingDays);
  const currentAvailableDays = clampNonNegative(balance.remainingDays);
  const maxAvailable = Math.max(currentAvailableDays, Math.max(0, totalEntitlement - pendingDays));

  if (statusUpper === "APPROVED") {
    return {
      status: "APPROVED",
      totalEntitlement,
      currentUsedDays,
      currentAvailableDays,
      restorableDays: 0,
      projectedUsedDays: currentUsedDays,
      projectedAvailableDays: currentAvailableDays,
      summaryText: `This cancellation has already been approved. No additional restoration will occur (Current Used: ${currentUsedDays}, Current Available: ${currentAvailableDays} of ${totalEntitlement}).`,
    };
  }

  if (statusUpper === "REJECTED" || statusUpper === "CANCELLED") {
    return {
      status: statusUpper === "REJECTED" ? "REJECTED" : "OTHER",
      totalEntitlement,
      currentUsedDays,
      currentAvailableDays,
      restorableDays: 0,
      projectedUsedDays: currentUsedDays,
      projectedAvailableDays: currentAvailableDays,
      summaryText: `This cancellation was ${statusUpper.toLowerCase()}. No leave balance was restored (Current Used: ${currentUsedDays}, Current Available: ${currentAvailableDays}).`,
    };
  }

  // PENDING: matches dbo.ProcessLeaveCancellationDecision (@DeductDays = MIN(CurrentUsedDays, RequestedDays))
  const restorableDays = Math.min(currentUsedDays, requestedDays);
  const projectedUsedDays = Math.max(0, currentUsedDays - restorableDays);
  const projectedAvailableDays = Math.min(maxAvailable, currentAvailableDays + restorableDays);

  if (restorableDays === 0) {
    return {
      status: "PENDING",
      totalEntitlement,
      currentUsedDays,
      currentAvailableDays,
      restorableDays: 0,
      projectedUsedDays: currentUsedDays,
      projectedAvailableDays: currentAvailableDays,
      summaryText: `Current Used Days is 0, so approving this cancellation will keep Used Days at ${currentUsedDays} and Available Days at ${currentAvailableDays}.`,
    };
  }

  return {
    status: "PENDING",
    totalEntitlement,
    currentUsedDays,
    currentAvailableDays,
    restorableDays,
    projectedUsedDays,
    projectedAvailableDays,
    summaryText: `Approving this cancellation will reduce Used Days from ${currentUsedDays} to ${projectedUsedDays} (restoring ${restorableDays}), increasing Available Days from ${currentAvailableDays} to ${projectedAvailableDays}.`,
  };
}
