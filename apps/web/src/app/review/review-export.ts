import { ReviewDetail } from "../models";

/** The audit trail as CSV, one row per event. */
export function auditCsv(detail: ReviewDetail): string {
  const rows = [
    [
      "event",
      "createdAt",
      "createdBy",
      "fromStatus",
      "toStatus",
      "overrideReasons",
    ],
    ...detail.audit.map((entry) => [
      entry.event,
      entry.createdAt,
      entry.createdByName || entry.createdBy || "",
      entry.fromStatus || "",
      entry.toStatus || "",
      entry.overrideReasons.join("; "),
    ]),
  ];
  return rows.map((row) => row.map(csvCell).join(",")).join("\n");
}

export function csvCell(value: string): string {
  if (/[",\n]/.test(value)) {
    return `"${value.replaceAll('"', '""')}"`;
  }
  return value;
}
