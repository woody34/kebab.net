import { ArticleSummary } from "../models";

export interface ArticleGroup {
  readonly category: string;
  readonly articles: ArticleSummary[];
}

/** Categories A to Z, articles within each in publication order. */
export function groupByCategory(
  articles: readonly ArticleSummary[],
): ArticleGroup[] {
  const map = new Map<string, ArticleSummary[]>();
  for (const article of articles) {
    const list = map.get(article.category) ?? [];
    list.push(article);
    map.set(article.category, list);
  }
  return [...map.entries()]
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([category, list]) => ({ category, articles: list }));
}

/** The reading order the side nav shows, flattened. */
export function sideNavOrder(articles: readonly ArticleSummary[]): string[] {
  return groupByCategory(articles).flatMap((group) =>
    group.articles.map((article) => article.slug),
  );
}
