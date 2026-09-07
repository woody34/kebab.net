import { Injector, Service, inject } from "@angular/core";
import { Router } from "@angular/router";
import { ArticlesStore } from "../articles.service";
import { AssistantDock } from "../assistant/assistant-dock.service";
import { InboxStore } from "../inbox.service";
import { ProfileStore } from "../profile.service";
import { ReaderStore } from "../reader/reader-store.service";
import { ArticleRequests } from "../search/article-requests.service";
import { SessionStore } from "../session.service";
import { TenantStore } from "../tenant.service";
import { AgentAccess, AgentTool } from "./agent-access.service";
import {
  describeArticle,
  fail,
  findArticle,
  findCategory,
  json,
  normalizeTheme,
  text,
} from "./agent-tools";

/**
 * Tools available on every page while signed in: reading and filtering the
 * knowledge base, asking the in-app assistant, and the small account
 * actions an agent can finish for a new hire from one sentence. Registered
 * once by the app shell; page-specific tools live with their pages.
 */
@Service()
export class ShellAgentTools {
  private readonly access = inject(AgentAccess);
  private readonly injector = inject(Injector);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);
  private readonly articles = inject(ArticlesStore);
  private readonly reader = inject(ReaderStore);
  private readonly inbox = inject(InboxStore);
  private readonly tenant = inject(TenantStore);
  private readonly profiles = inject(ProfileStore);
  private readonly requests = inject(ArticleRequests);
  private readonly dock = inject(AssistantDock);

  constructor() {
    this.access.expose(this.tools(), this.injector);
  }

  private categories(): string[] {
    return [...new Set(this.articles.articles().map((a) => a.category))];
  }

  private signedIn(): boolean {
    return this.session.identity() !== null;
  }

  private tools(): AgentTool[] {
    const tools: AgentTool[] = [
      {
        name: "get_page_context",
        description:
          "Describe what the user is looking at right now: the page, the signed-in role, the theme, unread notifications, and details the current page adds (for an article: its title, category, version, steps, and the step in focus).",
        inputSchema: { type: "object", properties: {} },
        annotations: { readOnlyHint: true },
        execute: () => {
          const identity = this.session.identity();
          const page = this.access.pageContext();
          return json({
            url: this.router.url,
            signedIn: identity !== null,
            role: identity ? this.session.role() : null,
            theme: this.tenant.mode(),
            knowledgeBaseTitle: this.tenant.copy().knowledgeBaseTitle,
            articleCount: this.articles.articles().length,
            categories: this.categories(),
            savedArticles: this.reader.bookmarks().size,
            followedCategories: [...this.reader.subscriptions()],
            unreadNotifications: this.inbox.unread(),
            page: page ? page() : null,
          });
        },
      },
      {
        name: "list_articles",
        description:
          "List published articles, optionally within one category. Returns slug, title, category, version and publish date. Use the slug with open_article.",
        inputSchema: {
          type: "object",
          properties: {
            category: {
              type: "string",
              description: "Only articles in this category (case-insensitive).",
            },
          },
        },
        annotations: { readOnlyHint: true },
        execute: ({ category }) => {
          let list = this.articles.articles();
          if (typeof category === "string" && category.trim()) {
            const match = findCategory(this.categories(), category);
            if (!match) {
              return fail(
                `No category called "${category}". Categories: ${this.categories().join(", ")}.`,
              );
            }
            list = list.filter((a) => a.category === match);
          }
          return json(list.map(describeArticle));
        },
      },
      {
        name: "search_knowledge_base",
        description:
          "Search article titles and categories for a phrase, show the results on the knowledge base page, and return the matches.",
        inputSchema: {
          type: "object",
          properties: {
            query: { type: "string", description: "Words to search for." },
          },
          required: ["query"],
        },
        execute: async ({ query }) => {
          const term = String(query ?? "").trim();
          if (!term) {
            return fail("query is required.");
          }
          const needle = term.toLowerCase();
          const matches = this.articles
            .articles()
            .filter(
              (a) =>
                a.title.toLowerCase().includes(needle) ||
                a.category.toLowerCase().includes(needle),
            );
          await this.router.navigate(["/"], {
            queryParams: { q: term, category: null },
            queryParamsHandling: "merge",
          });
          return json({ query: term, results: matches.map(describeArticle) });
        },
      },
      {
        name: "open_article",
        description:
          "Open an article by slug or title. Once open, use list_steps and go_to_step to walk the user through it.",
        inputSchema: {
          type: "object",
          properties: {
            article: {
              type: "string",
              description:
                "The article's slug, or enough of its title to be unambiguous.",
            },
          },
          required: ["article"],
        },
        execute: async ({ article }) => {
          const found = findArticle(
            this.articles.articles(),
            String(article ?? ""),
          );
          if (!found) {
            return fail(
              `No article matches "${article}". Try list_articles or search_knowledge_base first.`,
            );
          }
          await this.router.navigate(["/articles", found.slug]);
          return text(`Opened "${found.title}" (${found.category}).`);
        },
      },
      {
        name: "filter_articles",
        description:
          "Show the knowledge base list filtered and sorted: by category, saved-only, and sort order. Omit a field to leave it as it is; pass an empty string to clear it.",
        inputSchema: {
          type: "object",
          properties: {
            category: {
              type: "string",
              description: "Category name, or empty to show all.",
            },
            savedOnly: {
              type: "boolean",
              description: "Only the user's saved articles.",
            },
            sort: {
              type: "string",
              enum: ["category", "title", "newest"],
              description: "Order of the list.",
            },
          },
        },
        execute: async ({ category, savedOnly, sort }) => {
          const params: Record<string, string | null> = {};
          if (typeof category === "string") {
            if (!category.trim()) {
              params["category"] = null;
            } else {
              const match = findCategory(this.categories(), category);
              if (!match) {
                return fail(
                  `No category called "${category}". Categories: ${this.categories().join(", ")}.`,
                );
              }
              params["category"] = match;
            }
          }
          if (typeof savedOnly === "boolean") {
            params["filter"] = savedOnly ? "saved" : null;
          }
          if (typeof sort === "string") {
            if (!["category", "title", "newest"].includes(sort)) {
              return fail(`sort must be category, title, or newest.`);
            }
            params["sort"] = sort === "category" ? null : sort;
          }
          await this.router.navigate(["/"], {
            queryParams: params,
            queryParamsHandling: "merge",
          });
          return text(
            `Showing ${params["filter"] === "saved" ? "saved " : ""}articles${
              params["category"] ? ` in ${params["category"]}` : ""
            }${sort ? `, sorted by ${sort}` : ""}.`,
          );
        },
      },
      {
        name: "ask_assistant",
        description:
          "Ask the knowledge base's own assistant a question. It answers only from published articles, cites the ones it used, and says when nothing covers the question. Opens the assistant panel so the user sees the conversation.",
        inputSchema: {
          type: "object",
          properties: {
            question: {
              type: "string",
              description: "The question, in plain language.",
            },
          },
          required: ["question"],
        },
        annotations: { untrustedContentHint: true },
        execute: async ({ question }, client) => {
          const asked = String(question ?? "").trim();
          if (!asked) {
            return fail("question is required.");
          }
          const { AssistantStore } =
            await import("../assistant/assistant-store.service");
          const store = this.injector.get(AssistantStore);
          if (store.phase() === "offer" || store.phase() === "error") {
            await store.enable();
          }
          if (store.phase() === "unsupported") {
            return fail("The assistant is not available in this browser.");
          }
          if (store.phase() !== "ready") {
            return fail(
              "The assistant is still loading its model. Ask again shortly.",
            );
          }
          if (store.busy()) {
            return fail("The assistant is already answering another question.");
          }
          this.dock.open();
          const stop = (): void => store.stop();
          client.signal.addEventListener("abort", stop, { once: true });
          try {
            await store.ask(asked);
          } finally {
            client.signal.removeEventListener("abort", stop);
          }
          const turn = store.turns().at(-1);
          if (!turn || turn.question !== asked) {
            return fail("The assistant did not answer.");
          }
          return json({
            answer: turn.answer(),
            state: turn.state(),
            coveredByKnowledgeBase: !turn.uncovered(),
            sources: turn
              .sources()
              .map((s) => ({ slug: s.slug, title: s.title })),
          });
        },
      },
      {
        name: "request_article",
        description:
          "Ask the writing team for an article the knowledge base does not have. Use after a search or ask_assistant found nothing. The user is asked to allow it first.",
        inputSchema: {
          type: "object",
          properties: {
            topic: {
              type: "string",
              description: "What should be written up.",
            },
            details: {
              type: "string",
              description: "Anything more the writers should know.",
            },
          },
          required: ["topic"],
        },
        annotations: { consequentialHint: true },
        execute: async ({ topic, details }, client) => {
          const subject = String(topic ?? "").trim();
          if (!subject) {
            return fail("topic is required.");
          }
          const allowed = await this.access.confirm(
            `Request an article: "${subject}"`,
            "The request goes to the writing team's queue and you are notified when it publishes.",
            client.signal,
          );
          if (!allowed) {
            return fail("The user declined to request this article.");
          }
          await this.requests.submit({
            topic: subject,
            query: subject,
            context:
              typeof details === "string" && details.trim() ? details : null,
          });
          return text(`Requested an article on "${subject}".`);
        },
      },
      {
        name: "set_theme",
        description: "Switch the app between light, dark, and system theme.",
        inputSchema: {
          type: "object",
          properties: {
            mode: { type: "string", enum: ["light", "dark", "system"] },
          },
          required: ["mode"],
        },
        execute: ({ mode }) => {
          const theme = normalizeTheme(String(mode ?? ""));
          if (!theme) {
            return fail("mode must be light, dark, or system.");
          }
          this.tenant.choose(theme);
          return text(`Theme set to ${theme}.`);
        },
      },
      {
        name: "follow_category",
        description:
          "Follow or unfollow a category so the user is notified when its articles change.",
        inputSchema: {
          type: "object",
          properties: {
            category: { type: "string" },
            follow: {
              type: "boolean",
              description: "true to follow, false to unfollow. Default true.",
            },
          },
          required: ["category"],
        },
        execute: async ({ category, follow }) => {
          const match = findCategory(this.categories(), String(category ?? ""));
          if (!match) {
            return fail(`No category called "${category}".`);
          }
          const want = follow !== false;
          if (this.reader.isSubscribed(match) === want) {
            return text(
              `Already ${want ? "following" : "not following"} ${match}.`,
            );
          }
          const result = await this.reader.toggleSubscription(match);
          if (result === null) {
            return fail(`Could not update the follow state for ${match}.`);
          }
          return text(`${result ? "Following" : "Unfollowed"} ${match}.`);
        },
      },
      {
        name: "save_article",
        description:
          "Save (bookmark) an article for the user, or remove it from their saved list.",
        inputSchema: {
          type: "object",
          properties: {
            article: { type: "string", description: "Slug or title." },
            saved: {
              type: "boolean",
              description: "true to save, false to remove. Default true.",
            },
          },
          required: ["article"],
        },
        execute: async ({ article, saved }) => {
          const found = findArticle(
            this.articles.articles(),
            String(article ?? ""),
          );
          if (!found) {
            return fail(`No article matches "${article}".`);
          }
          const want = saved !== false;
          if (this.reader.isBookmarked(found.slug) === want) {
            return text(
              `"${found.title}" is already ${want ? "saved" : "not saved"}.`,
            );
          }
          const result = await this.reader.toggleBookmark(found.slug);
          if (result === null) {
            return fail(`Could not update "${found.title}".`);
          }
          return text(`${result ? "Saved" : "Removed"} "${found.title}".`);
        },
      },
      {
        name: "list_notifications",
        description:
          "List the user's notifications, newest first, with read state.",
        inputSchema: { type: "object", properties: {} },
        annotations: { readOnlyHint: true },
        execute: () =>
          json(
            this.inbox.items().map((item) => ({
              id: item.id,
              title: item.title,
              body: item.body,
              link: item.href ?? null,
              createdAt: item.createdAt,
              read: !!item.readAt,
            })),
          ),
      },
      {
        name: "mark_all_notifications_read",
        description: "Mark every notification as read.",
        inputSchema: { type: "object", properties: {} },
        execute: async () => {
          const unread = this.inbox.unread();
          if (unread === 0) {
            return text("There are no unread notifications.");
          }
          await this.inbox.markAllRead();
          return text(
            `Marked ${unread} notification${unread === 1 ? "" : "s"} as read.`,
          );
        },
      },
      {
        name: "open_settings",
        description:
          "Open the Settings page and bring one section into view: profile, appearance, notifications, or agent (agent access).",
        inputSchema: {
          type: "object",
          properties: {
            section: {
              type: "string",
              enum: ["profile", "appearance", "notifications", "agent"],
            },
          },
        },
        execute: async ({ section }) => {
          const ids: Record<string, string> = {
            profile: "profile",
            appearance: "appearance",
            notifications: "inbox",
            agent: "agent",
          };
          const id = typeof section === "string" ? ids[section] : undefined;
          await this.router.navigate(["/settings"], {
            queryParams: id ? { focus: id } : {},
          });
          return text(
            id ? `Opened Settings at ${section}.` : "Opened Settings.",
          );
        },
      },
      {
        name: "update_profile",
        description:
          "Update the user's profile: display name, job title, credentials, or bio. Only the fields given change. The user is asked to allow it first.",
        inputSchema: {
          type: "object",
          properties: {
            displayName: { type: "string" },
            title: { type: "string" },
            credentials: { type: "string" },
            bio: { type: "string" },
          },
        },
        annotations: { consequentialHint: true },
        execute: async (args, client) => {
          const current = this.profiles.profile();
          if (!current) {
            return fail("The profile has not loaded yet.");
          }
          const next = {
            displayName:
              typeof args["displayName"] === "string" &&
              args["displayName"].trim()
                ? args["displayName"].trim()
                : current.displayName,
            title: pick(args["title"], current.title),
            credentials: pick(args["credentials"], current.credentials),
            bio: pick(args["bio"], current.bio),
            displayConsent: current.displayConsent,
          };
          const changes = (
            ["displayName", "title", "credentials", "bio"] as const
          ).filter((key) => (next[key] ?? null) !== (current[key] ?? null));
          if (changes.length === 0) {
            return text("Nothing to change.");
          }
          const allowed = await this.access.confirm(
            "Update your profile",
            changes
              .map((key) => `${key}: ${next[key] ?? "(cleared)"}`)
              .join("\n"),
            client.signal,
          );
          if (!allowed) {
            return fail("The user declined the profile change.");
          }
          const problem = await this.profiles.trySave(next);
          if (problem) {
            return fail(`The profile could not be saved: ${problem}`);
          }
          return text(`Updated ${changes.join(", ")}.`);
        },
      },
    ];
    return tools.map((tool) => ({
      ...tool,
      execute: (
        args: Record<string, unknown>,
        client: { signal: AbortSignal },
      ) =>
        this.signedIn()
          ? tool.execute(args, client)
          : fail("Nobody is signed in. Ask the user to sign in first."),
    }));
  }
}

function pick(
  value: unknown,
  fallback: string | null | undefined,
): string | null {
  if (typeof value !== "string") {
    return fallback ?? null;
  }
  return value.trim() || null;
}
