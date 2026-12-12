"use client";

import LeaveApprovalQueueView from "../approvals/LeaveApprovalQueueView";

// Renders the dedicated HR Final Leave Approvals page (Level 2 final review queue).
export default function HrLeaveApprovalsPage() {
  return <LeaveApprovalQueueView forcedAuthority="HR" />;
}
