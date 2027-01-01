"use client";

import { Chip } from "@mui/material";
import { translateStatus, type AppLocale } from "@/lib/i18n";

export function StatusChip({ value, locale = "en" }: { value: string; locale?: AppLocale }) {
  let color: "default" | "primary" | "success" | "warning" | "error" | "info" = "default";

  if (["Approved", "HumanApproved", "Completed", "Active"].includes(value)) {
    color = "success";
  } else if (
    ["PendingReview", "PendingHumanReview", "UnderReview", "Submitted", "Queued", "ExtractingText", "AiExtracting", "InProgress", "Planning"].includes(value)
  ) {
    color = "warning";
  } else if (["Overdue", "Rejected", "HumanRejected", "Failed", "OnHold"].includes(value)) {
    color = "error";
  } else if (["Extracted", "RevisionRequested", "NeedsClarification"].includes(value)) {
    color = "info";
  }

  const label = translateStatus(locale, value);
  return <Chip label={label} color={color} size="small" variant="outlined" sx={{ fontWeight: 600 }} />;
}
