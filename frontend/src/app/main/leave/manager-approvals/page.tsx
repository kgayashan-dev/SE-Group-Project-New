"use client";

import LeaveApprovalQueueView from "../approvals/LeaveApprovalQueueView";

// Renders the dedicated Manager Leave Approvals page (Level 1 review queue).
export default function ManagerLeaveApprovalsPage() {
  return <LeaveApprovalQueueView forcedAuthority="MANAGER" />;
}
