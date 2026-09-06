export interface ArticleSummary {
  articleId?: string;
  slug: string;
  title: string;
  category: string;
  stale: boolean;
  version?: string | null;
  publishedAt?: string | null;
  tags?: string[];
}

export interface VersionEntry {
  version?: string | null;
  publishedAt: string;
  current: boolean;
}

export interface SessionIdentity {
  uid: string;
  name?: string | null;
  email?: string | null;
  roles: string[];
}

export interface DemoAccount {
  email: string;
  password: string;
  name: string;
  roles: string[];
}

export interface InboxItem {
  id: string;
  kind: string;
  title: string;
  body: string;
  href?: string | null;
  readAt?: string | null;
  createdAt: string;
}

/** Absolute, local, readable: "Sep 6, 2026, 12:40 PM". */
export function formatWhen(iso: string | null | undefined): string {
  if (!iso) {
    return "";
  }
  const then = Date.parse(iso);
  if (Number.isNaN(then)) {
    return iso;
  }
  return new Date(then).toLocaleString(undefined, {
    month: "short",
    day: "numeric",
    year: "numeric",
    hour: "numeric",
    minute: "2-digit",
  });
}

export function relativeWhen(iso: string | null | undefined): string {
  if (!iso) {
    return "";
  }
  const then = Date.parse(iso);
  if (Number.isNaN(then)) {
    return iso;
  }
  const minutes = Math.round((Date.now() - then) / 60_000);
  if (Math.abs(minutes) < 1) {
    return "just now";
  }
  if (Math.abs(minutes) < 60) {
    return `${Math.abs(minutes)} min ago`;
  }
  const hours = Math.round(minutes / 60);
  if (Math.abs(hours) < 24) {
    return `${Math.abs(hours)}h ago`;
  }
  const days = Math.round(hours / 24);
  if (days === 1) {
    return "yesterday";
  }
  if (days < 30) {
    return `${days} days ago`;
  }
  return new Date(then).toLocaleDateString(undefined, {
    month: "short",
    day: "numeric",
    year: "numeric",
  });
}

/** Calendar-day age used on the review queue (`today` / `yesterday` / `N days ago`). */
export function queueAge(iso: string | null | undefined): string {
  if (!iso) {
    return "";
  }
  const then = Date.parse(iso);
  if (Number.isNaN(then)) {
    return iso;
  }
  const startOfToday = new Date();
  startOfToday.setHours(0, 0, 0, 0);
  const startOfThen = new Date(then);
  startOfThen.setHours(0, 0, 0, 0);
  const days = Math.round(
    (startOfToday.getTime() - startOfThen.getTime()) / 86_400_000,
  );
  if (days <= 0) {
    return "today";
  }
  if (days === 1) {
    return "yesterday";
  }
  if (days < 30) {
    return `${days} days ago`;
  }
  return new Date(then).toLocaleDateString(undefined, {
    month: "short",
    day: "numeric",
    year: "numeric",
  });
}

/**
 * Intrinsic size of one image referenced by an article body, measured by the
 * server at ingest and keyed by the URL that appears in the body.
 */
export interface ArticleImageSize {
  url: string;
  width: number;
  height: number;
}
