import {
  Service,
  WritableSignal,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { ApiService } from "../api.service";
import { DataCache } from "../data-cache.service";
import { ArticleSummary } from "../models";
import { ArticlesStore } from "../articles.service";
import { SessionStore } from "../session.service";
import { ArticleRequests } from "../search/article-requests.service";
import { AgentAccess } from "../agent/agent-access.service";
import {
  actionLabel,
  looksLikeAction,
  parseRoute,
  routable,
  routePrompt,
  routeSchema,
} from "./tool-routing";
import { TenantStore } from "../tenant.service";
import {
  AssistantSession,
  ModelApi,
  ModelAvailability,
  createSession,
  findModelApi,
  modelAvailability,
  startsWithoutAsking,
} from "./prompt-api";
import { createWebLlmSession, webLlmAvailability } from "./web-llm";
import { looksUncovered } from "./answer-format";
import {
  RetrievedArticle,
  buildContext,
  catalogContext,
  citedArticles,
  rankArticles,
  rankWithBodies,
} from "./retrieval";

/**
 * unsupported  no built-in model here, so the dock renders nothing
 * offer        a model is usable; the user has not asked for it yet
 * loading      creating the session, possibly downloading the model
 * ready        the bubble is live and questions can be asked
 * error        loading failed; the dock offers a retry
 */
export type AssistantPhase =
  "unsupported" | "offer" | "loading" | "ready" | "error";

export type TurnState =
  "thinking" | "streaming" | "done" | "stopped" | "failed";

/** A past conversation as listed in the history view. */
export interface ChatSummary {
  readonly id: string;
  readonly title: string;
  readonly updatedAt: string;
}

/** What is persisted per conversation, in this browser, per signed-in user. */
interface StoredChat {
  id: string;
  title: string;
  updatedAt: string;
  turns: {
    question: string;
    answer: string;
    failed: boolean;
    stopped?: boolean;
    uncovered?: boolean;
    requested?: boolean;
    action?: { label: string; ok: boolean };
    sources: { slug: string; title: string }[];
  }[];
}

const CHATS_KEY = "kb-assistant-chats";
const MAX_CHATS = 30;
const TITLE_LENGTH = 64;

/**
 * Which model answers. "builtin" is the browser's own (Chrome and Edge: no
 * download, better answers). "webllm" is the one this app ships, for every
 * other browser with WebGPU.
 */
export type AssistantEngine = "builtin" | "webllm";

/** Where an article request for an uncovered question stands. */
export type RequestState = "idle" | "sending" | "sent" | "failed";

/** An app action the assistant carried out for this turn. */
export interface TurnAction {
  readonly label: string;
  readonly ok: boolean;
}

export interface AssistantTurn {
  readonly id: number;
  readonly question: string;
  /** Set when the turn ran a tool instead of, or before, answering. */
  readonly action: WritableSignal<TurnAction | null>;
  readonly answer: WritableSignal<string>;
  readonly sources: WritableSignal<ArticleSummary[]>;
  readonly state: WritableSignal<TurnState>;
  /** The knowledge base has nothing for this question. */
  readonly uncovered: WritableSignal<boolean>;
  readonly request: WritableSignal<RequestState>;
}

/** Articles considered per question: enough to cover, few enough to fit. */
const CANDIDATES = 5;
const GROUNDED = 3;

function systemPrompt(company: string): string {
  return [
    `You are the ${company} knowledge base assistant.`,
    "Answer only from the ARTICLES block of the current message.",
    "If the articles do not answer the question, say so in one sentence and name the closest article.",
    "Never invent article titles, steps, links, or product behaviour.",
    "Refer to an article by its exact title in quotes.",
    "Format the answer as light Markdown: one short lead sentence, a blank line, then the details.",
    "Whenever the answer involves doing things in order, write a numbered list: each step on its own line, starting with '1. ', '2. ', '3. '. Put a line break before every number. Never write steps inside a paragraph.",
    "Example of the required shape:\nTo export a report:\n\n1. Open **Reports**.\n2. Choose a date range.\n3. Click **Export**.",
    "Use a short bullet list ('- ') for options that are not ordered.",
    "Bold the names of buttons, tabs, and menus with **double asterisks**. No headings, tables, or code blocks.",
    "Keep it under 120 words.",
  ].join(" ");
}

@Service()
export class AssistantStore {
  private readonly articles = inject(ArticlesStore);
  private readonly cache = inject(DataCache).scope("kb");
  private readonly tenant = inject(TenantStore);
  private readonly http = inject(ApiService);
  private readonly requests = inject(ArticleRequests);
  private readonly access = inject(AgentAccess);

  readonly phase = signal<AssistantPhase>("unsupported");
  /** Model download progress, 0..1, while `phase` is "loading". */
  readonly progress = signal(0);
  readonly error = signal<string | null>(null);
  readonly turns = signal<AssistantTurn[]>([]);
  readonly busy = signal(false);
  readonly ready = computed(() => this.phase() === "ready");

  /** Saved conversations for the signed-in user, newest first. */
  private readonly chats = signal<StoredChat[]>([]);
  readonly history = computed<ChatSummary[]>(() =>
    this.chats().map(({ id, title, updatedAt }) => ({ id, title, updatedAt })),
  );
  /**
   * Questions this user asked before that were answered from articles which
   * are still published, newest first and de-duplicated. Anything whose
   * sources have since been unpublished falls out on its own.
   */
  readonly recentQuestions = computed<string[]>(() => {
    const live = new Set(this.articles.articles().map((a) => a.slug));
    const seen = new Set<string>();
    const out: string[] = [];
    for (const chat of this.chats()) {
      for (const turn of [...chat.turns].reverse()) {
        const key = turn.question.trim().toLowerCase();
        const grounded = turn.sources.some((source) => live.has(source.slug));
        if (turn.failed || !grounded || seen.has(key)) {
          continue;
        }
        seen.add(key);
        out.push(turn.question.trim());
      }
    }
    return out;
  });

  /** The saved conversation the current turns belong to, once persisted. */
  readonly activeChatId = signal<string | null>(null);
  private readonly session$ = inject(SessionStore);
  private storageKey: string | null = null;

  private api: ModelApi | null = null;
  readonly engine = signal<AssistantEngine | null>(null);
  private session: AssistantSession | null = null;
  private inFlight: AbortController | null = null;
  private nextId = 1;

  constructor() {
    void this.probe();
    // History is per user and per browser; a different identity gets its
    // own list and never sees another's questions.
    effect(() => {
      const uid = this.session$.identity()?.uid ?? null;
      untracked(() => this.loadChats(uid));
    });
  }

  /**
   * Decide whether the dock appears at all, and which model answers.
   *
   * Feature detection alone, no browser sniffing: a model the browser
   * already has is worth using wherever it turns up, and asking the API
   * whether it is usable is a better test than asking who made the browser.
   * Chromium builds other than Chrome and Edge do expose one.
   */
  private async probe(): Promise<void> {
    if (typeof window === "undefined") {
      return;
    }
    this.api = findModelApi(window);
    const builtin = await modelAvailability(this.api);
    if (builtin !== "unavailable") {
      this.begin("builtin", builtin);
      return;
    }
    // No model in the browser: fall back to the one this app ships, which
    // asks only for WebGPU.
    const fallback = await webLlmAvailability(navigator);
    if (fallback !== "unavailable") {
      this.begin("webllm", fallback);
    }
  }

  /** Start now when nothing needs downloading, otherwise offer the button. */
  private begin(
    engine: AssistantEngine,
    availability: ModelAvailability,
  ): void {
    this.engine.set(engine);
    if (startsWithoutAsking(availability)) {
      // Already on the machine: starting takes about a second and no
      // network, so there is nothing to ask permission for. The pill still
      // appears for that second, then becomes the bubble.
      void this.enable();
      return;
    }
    // Anything else means a download, which stays behind the button.
    this.phase.set("offer");
  }

  /** Load the agent: download the model if needed, then open a session. */
  async enable(): Promise<void> {
    if (
      !this.engine() ||
      this.phase() === "loading" ||
      this.phase() === "ready"
    ) {
      return;
    }
    this.phase.set("loading");
    this.progress.set(0);
    this.error.set(null);
    try {
      this.session = await this.openSession();
      this.phase.set("ready");
    } catch (error) {
      this.session = null;
      this.phase.set("error");
      this.error.set(describeModelError(error));
    }
  }

  /**
   * Open the browser's model, and fall back to ours if it will not open. A
   * browser can advertise a model and still fail to hand one over; a working
   * assistant matters more than which model is behind it.
   */
  private async openSession(): Promise<AssistantSession> {
    const onProgress = (fraction: number) => this.progress.set(fraction);
    try {
      return await this.newSession(onProgress);
    } catch (error) {
      if (
        this.engine() !== "builtin" ||
        (await webLlmAvailability(navigator)) === "unavailable"
      ) {
        throw error;
      }
      this.engine.set("webllm");
      this.progress.set(0);
      return this.newSession(onProgress);
    }
  }

  /** Ask the agent a question and stream the answer into a new turn. */
  async ask(question: string): Promise<void> {
    const asked = question.trim();
    const session = this.session;
    if (!asked || this.busy() || !session) {
      return;
    }
    const turn: AssistantTurn = {
      id: this.nextId++,
      question: asked,
      action: signal<TurnAction | null>(null),
      answer: signal(""),
      sources: signal<ArticleSummary[]>([]),
      state: signal<TurnState>("thinking"),
      uncovered: signal(false),
      request: signal<RequestState>("idle"),
    };
    this.turns.update((turns) => [...turns, turn]);
    this.busy.set(true);
    const controller = new AbortController();
    this.inFlight = controller;
    try {
      if (await this.act(session, turn, controller.signal)) {
        return;
      }
      const grounded = await this.ground(asked);
      turn.state.set("streaming");
      const answer = await this.prompt(
        session,
        this.message(asked, grounded),
        asked,
        controller.signal,
        (delta) => turn.answer.update((text) => text + delta),
      );
      turn.answer.set(answer.trim());
      const offered = grounded.map((source) => source.article);
      const cited = citedArticles(answer, offered);
      const uncovered = looksUncovered(answer, grounded.length);
      turn.uncovered.set(uncovered);
      turn.sources.set(
        uncovered && cited.length === 0
          ? []
          : cited.length > 0
            ? cited
            : offered.slice(0, 2),
      );
      turn.state.set("done");
    } catch (error) {
      if (controller.signal.aborted) {
        // Whatever streamed so far stays, marked as cut short.
        turn.state.set("stopped");
      } else {
        turn.answer.set(describeModelError(error));
        turn.state.set("failed");
      }
    } finally {
      this.inFlight = null;
      this.busy.set(false);
      this.persist();
    }
  }

  /**
   * Requests to do something go to the app's own tools (the WebMCP surface
   * pages expose) rather than to the articles. A one-shot routing prompt
   * with a constrained JSON reply picks the tool; the tool runs through the
   * usual logging and confirmations; its result becomes the answer. Returns
   * false when the message is a question after all.
   */
  private async act(
    session: AssistantSession,
    turn: AssistantTurn,
    signal: AbortSignal,
  ): Promise<boolean> {
    const tools = routable(this.access.catalog());
    if (!tools.length || !looksLikeAction(turn.question)) {
      return false;
    }
    let call = null;
    try {
      const reply = await session.prompt(routePrompt(tools, turn.question), {
        signal,
        json: routeSchema(tools),
      });
      call = parseRoute(reply, tools);
    } catch (error) {
      if (signal.aborted) {
        throw error;
      }
      // A model that cannot route just answers from the articles instead.
      return false;
    }
    if (!call) {
      return false;
    }
    turn.state.set("streaming");
    const result = await this.access.invoke(call.tool, call.args, signal);
    const text = result.content.map((block) => block.text).join("\n");
    turn.action.set({ label: actionLabel(call), ok: result.isError !== true });
    turn.answer.set(result.isError ? text : (summarizeResult(text) ?? "Done."));
    turn.state.set(result.isError ? "failed" : "done");
    this.persist();
    return true;
  }

  /**
   * Ask the writing team for an article on an uncovered question. Goes to
   * the same queue as the search palette's "Request this article".
   */
  async requestArticle(turn: AssistantTurn): Promise<void> {
    if (turn.request() === "sending" || turn.request() === "sent") {
      return;
    }
    turn.request.set("sending");
    try {
      await this.requests.submit({
        topic: turn.question,
        query: turn.question,
        context: turn.answer()
          ? `Asked the assistant, which answered: ${turn.answer()}`
          : null,
      });
      turn.request.set("sent");
      this.persist();
    } catch {
      turn.request.set("failed");
    }
  }

  /** Stop the answer in progress; whatever streamed so far is kept. */
  stop(): void {
    this.inFlight?.abort();
  }

  /** Start a fresh conversation, dropping the model's memory of this one. */
  async reset(): Promise<void> {
    this.stop();
    this.turns.set([]);
    this.activeChatId.set(null);
    await this.restartSession();
  }

  /**
   * Reopen a saved conversation. The model starts a clean session, so it
   * does not remember these turns, but every answer is grounded in the
   * articles anyway; only follow-up pronouns lose their referent.
   */
  async open(id: string): Promise<void> {
    const chat = this.chats().find((candidate) => candidate.id === id);
    if (!chat || this.busy()) {
      return;
    }
    this.stop();
    const known = new Map(
      this.articles.articles().map((article) => [article.slug, article]),
    );
    this.turns.set(
      chat.turns.map((turn) => ({
        id: this.nextId++,
        question: turn.question,
        action: signal<TurnAction | null>(turn.action ?? null),
        answer: signal(turn.answer),
        sources: signal(
          turn.sources
            .map((source) => known.get(source.slug))
            .filter((article): article is ArticleSummary => !!article),
        ),
        state: signal<TurnState>(
          turn.failed ? "failed" : turn.stopped ? "stopped" : "done",
        ),
        uncovered: signal(turn.uncovered ?? false),
        request: signal<RequestState>(turn.requested ? "sent" : "idle"),
      })),
    );
    this.activeChatId.set(id);
    await this.restartSession();
  }

  remove(id: string): void {
    this.chats.update((chats) => chats.filter((chat) => chat.id !== id));
    this.saveChats();
    if (this.activeChatId() === id) {
      this.turns.set([]);
      this.activeChatId.set(null);
    }
  }

  /** Write the current turns into the active chat, creating it if needed. */
  private persist(): void {
    const turns = this.turns().filter((turn) => turn.state() !== "thinking");
    if (!turns.length || !this.storageKey) {
      return;
    }
    let id = this.activeChatId();
    if (!id) {
      id = `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 8)}`;
      this.activeChatId.set(id);
    }
    const first = turns[0]?.question ?? "";
    const stored: StoredChat = {
      id,
      title:
        first.length > TITLE_LENGTH
          ? `${first.slice(0, TITLE_LENGTH - 1).trimEnd()}…`
          : first,
      updatedAt: new Date().toISOString(),
      turns: turns.map((turn) => ({
        question: turn.question,
        answer: turn.answer(),
        failed: turn.state() === "failed",
        stopped: turn.state() === "stopped",
        uncovered: turn.uncovered(),
        requested: turn.request() === "sent",
        action: turn.action() ?? undefined,
        sources: turn.sources().map(({ slug, title }) => ({ slug, title })),
      })),
    };
    this.chats.update((chats) =>
      [stored, ...chats.filter((chat) => chat.id !== id)].slice(0, MAX_CHATS),
    );
    this.saveChats();
  }

  private loadChats(uid: string | null): void {
    this.stop();
    this.turns.set([]);
    this.activeChatId.set(null);
    this.storageKey = uid ? `${CHATS_KEY}:${uid}` : null;
    if (!this.storageKey) {
      this.chats.set([]);
      return;
    }
    try {
      const raw = localStorage.getItem(this.storageKey);
      const parsed: unknown = raw ? JSON.parse(raw) : [];
      this.chats.set(Array.isArray(parsed) ? parsed.filter(isStoredChat) : []);
    } catch {
      this.chats.set([]);
    }
  }

  private saveChats(): void {
    if (!this.storageKey) {
      return;
    }
    try {
      localStorage.setItem(this.storageKey, JSON.stringify(this.chats()));
    } catch {
      // Storage full or blocked: the conversation still works, unsaved.
    }
  }

  private async restartSession(): Promise<void> {
    if (!this.session) {
      return;
    }
    this.busy.set(true);
    this.session.destroy();
    this.session = null;
    try {
      this.session = await this.newSession();
    } catch (error) {
      this.phase.set("error");
      this.error.set(describeModelError(error));
    } finally {
      this.busy.set(false);
    }
  }

  private newSession(
    onProgress?: (fraction: number) => void,
  ): Promise<AssistantSession> {
    const options = {
      systemPrompt: systemPrompt(this.tenant.copy().companyName),
      onProgress,
    };
    if (this.engine() === "webllm") {
      return createWebLlmSession(options);
    }
    if (!this.api) {
      throw new Error("No on-device model.");
    }
    return createSession(this.api, options);
  }

  /**
   * Pick the articles to answer from: rank titles and tags first, fetch only
   * those bodies (through the same cache the reader uses, so an article
   * already read costs nothing), then re-rank on what the bodies say.
   */
  private async ground(question: string): Promise<RetrievedArticle[]> {
    const shortlist = rankArticles(
      this.articles.articles(),
      question,
      CANDIDATES,
    );
    const withBodies = await Promise.all(
      shortlist.map(async (article) => ({
        article,
        body: await this.body(article.slug),
      })),
    );
    return rankWithBodies(withBodies, question, GROUNDED);
  }

  private async body(slug: string): Promise<string | null> {
    try {
      const detail = await this.cache.get<{ body?: string }>(
        `/api/kb/articles/${encodeURIComponent(slug)}`,
      );
      return detail.body ?? null;
    } catch {
      // A body that will not load just means a thinner answer, not a failure.
      return null;
    }
  }

  private message(question: string, sources: RetrievedArticle[]): string {
    const context =
      sources.length > 0
        ? buildContext(sources, question)
        : `No article matched. The knowledge base contains:\n${catalogContext(
            this.articles.articles(),
          )}`;
    return `ARTICLES\n${context}\n\nQUESTION\n${question}`;
  }

  /**
   * One session carries the conversation, so follow-up questions work. If it
   * runs out of context the session is rebuilt and the question retried once,
   * which is the only way a long chat recovers on a small on-device model.
   */
  private async prompt(
    session: AssistantSession,
    text: string,
    question: string,
    signal: AbortSignal,
    onDelta: (delta: string) => void,
  ): Promise<string> {
    const ask = { signal, onDelta, remember: question };
    try {
      return await session.prompt(text, ask);
    } catch (error) {
      if (signal.aborted || !this.engine()) {
        throw error;
      }
      session.destroy();
      const fresh = await this.newSession();
      this.session = fresh;
      return fresh.prompt(text, ask);
    }
  }
}

function describeModelError(error: unknown): string {
  const name = error instanceof Error ? error.name : "";
  if (name === "NotAllowedError") {
    return "The browser blocked the on-device model for this site.";
  }
  if (name === "QuotaExceededError") {
    return "That question was too long for the on-device model. Try a shorter one.";
  }
  if (name === "NotSupportedError") {
    return "This browser has the assistant API but no usable model.";
  }
  return "The on-device model could not answer. Try again.";
}

function isStoredChat(value: unknown): value is StoredChat {
  if (typeof value !== "object" || value === null) {
    return false;
  }
  const chat = value as Record<string, unknown>;
  return (
    typeof chat["id"] === "string" &&
    typeof chat["title"] === "string" &&
    typeof chat["updatedAt"] === "string" &&
    Array.isArray(chat["turns"])
  );
}

/**
 * Tool results are either a sentence (actions) or JSON (read-only lookups).
 * JSON is rendered as a short bullet list so the chat never shows braces.
 */
function summarizeResult(text: string): string | null {
  const trimmed = text.trim();
  if (!trimmed) {
    return null;
  }
  if (!/^[[{]/.test(trimmed)) {
    return trimmed;
  }
  try {
    const value: unknown = JSON.parse(trimmed);
    if (Array.isArray(value) && value.length === 0) {
      return "Nothing to show.";
    }
    const lines = flatten(value, "", []);
    return lines.length ? lines.slice(0, 24).join("\n") : "Nothing to show.";
  } catch {
    return trimmed;
  }
}

function flatten(value: unknown, prefix: string, out: string[]): string[] {
  if (Array.isArray(value)) {
    if (value.length === 0) {
      out.push(`- ${prefix || "items"}: none`);
    }
    for (const item of value) {
      if (typeof item === "object" && item !== null) {
        const record = item as Record<string, unknown>;
        const head =
          record["title"] ?? record["label"] ?? record["name"] ?? record["id"];
        out.push(
          `- ${head !== undefined ? String(head) : JSON.stringify(item)}`,
        );
      } else {
        out.push(`- ${String(item)}`);
      }
    }
    return out;
  }
  if (typeof value === "object" && value !== null) {
    for (const [key, entry] of Object.entries(value)) {
      if (entry === null || entry === undefined || entry === "") {
        continue;
      }
      if (typeof entry === "object") {
        if (Array.isArray(entry) || Object.keys(entry).length) {
          out.push(`- ${key}:`);
          flatten(entry, key, out);
        }
      } else {
        out.push(`- ${key}: ${String(entry)}`);
      }
    }
    return out;
  }
  out.push(`- ${prefix ? `${prefix}: ` : ""}${String(value)}`);
  return out;
}
