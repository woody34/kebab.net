export interface ArticleSummary {
  slug: string;
  title: string;
  category: string;
  stale: boolean;
}

export interface VersionEntry {
  version?: string | null;
  publishedAt: string;
  current: boolean;
}
