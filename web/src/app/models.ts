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
