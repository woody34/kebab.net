import {
  DestroyRef,
  EnvironmentInjector,
  Injector,
  Service,
  WebMcpToolDescriptor,
  computed,
  createEnvironmentInjector,
  declareExperimentalWebMcpTool,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import {
  ToolResult,
  fail,
  readAccess,
  summarize,
  writeAccess,
} from "./agent-tools";

/** The subset of JSON Schema the tools here describe their inputs with. */
export type AgentSchemaProperty =
  | { type: "string"; description?: string; enum?: readonly string[] }
  | {
      type: "number" | "integer";
      description?: string;
      minimum?: number;
      maximum?: number;
    }
  | { type: "boolean"; description?: string };

export interface AgentSchema {
  type: "object";
  properties?: Readonly<Record<string, AgentSchemaProperty>>;
  required?: readonly string[];
  additionalProperties?: boolean;
}

export interface AgentClient {
  signal: AbortSignal;
}

/**
 * A WebMCP tool as the app declares it. `readOnlyHint` marks tools that
 * change nothing the user can see; `consequentialHint` marks the ones that
 * also ask the user to allow the call before it runs.
 */
export interface AgentTool {
  name: string;
  description: string;
  inputSchema: AgentSchema;
  execute: (
    args: Record<string, unknown>,
    client: AgentClient,
  ) => ToolResult | Promise<ToolResult>;
  annotations?: {
    readOnlyHint?: boolean;
    consequentialHint?: boolean;
    untrustedContentHint?: boolean;
  };
}

export interface AgentActivity {
  at: string;
  tool: string;
  summary: string;
  ok: boolean;
}

/** A consequential tool waiting for the user to allow it. */
export interface AgentConfirmation {
  title: string;
  detail: string | null;
  resolve: (allowed: boolean) => void;
}

interface Scope {
  tools: AgentTool[];
  parent: EnvironmentInjector;
  env: EnvironmentInjector | null;
}

const NO_SCHEMA: AgentSchema = { type: "object", properties: {} };

/**
 * Agent access: the app's WebMCP surface, behind an opt-in.
 *
 * Pages hand their tools to {@link expose}; each set lives in its own child
 * injector so Angular's `declareExperimentalWebMcpTool` unregisters the lot
 * when the page goes away, or when the user turns access off. Every call is
 * wrapped once here: it is logged for the activity list in Settings, counted
 * so the toolbar can show work in progress, and any thrown error comes back
 * to the agent as a result instead of an unhandled rejection.
 */
@Service()
export class AgentAccess {
  private readonly root = inject(EnvironmentInjector);

  /** The browser exposes `modelContext` (Chrome 146+ with the WebMCP flag). */
  readonly supported = hasModelContext();
  readonly enabled = signal(readAccess(storage()));
  /** Tools running right now. */
  readonly running = signal(0);
  readonly activity = signal<AgentActivity[]>([]);
  readonly confirmation = signal<AgentConfirmation | null>(null);
  private readonly scopes = signal<Scope[]>([]);
  /**
   * What the current page says about itself, folded into
   * `get_page_context`. A page sets it with {@link describePage} and it is
   * cleared when that page is destroyed.
   */
  readonly pageContext = signal<(() => Record<string, unknown>) | null>(null);

  /**
   * Every tool the current pages offer, regardless of the browser-agent
   * opt-in: the in-app assistant acts on the user's own request, through
   * the same confirmations.
   */
  readonly catalog = computed(() =>
    this.scopes().flatMap((scope) => scope.tools),
  );

  /** Run one tool by name on the assistant's behalf; logged like any call. */
  invoke(
    name: string,
    args: Record<string, unknown>,
    signal: AbortSignal,
  ): Promise<ToolResult> {
    const tool = this.catalog().find((candidate) => candidate.name === name);
    if (!tool) {
      return Promise.resolve(fail(`No tool called ${name} on this page.`));
    }
    return this.run(tool, args, { signal });
  }

  /** What an agent can call at this moment, for the Settings page. */
  readonly exposed = computed(() =>
    this.enabled() && this.supported
      ? this.scopes().flatMap((scope) =>
          scope.tools.map((tool) => ({
            name: tool.name,
            description: tool.description,
            readOnly: tool.annotations?.readOnlyHint === true,
            asks: tool.annotations?.consequentialHint === true,
          })),
        )
      : [],
  );

  constructor() {
    effect(() => {
      const on = this.enabled();
      untracked(() => {
        for (const scope of this.scopes()) {
          if (on) {
            this.register(scope);
          } else {
            this.unregister(scope);
          }
        }
      });
    });
  }

  setEnabled(on: boolean): void {
    writeAccess(storage(), on);
    this.enabled.set(on);
  }

  /**
   * Offer tools for as long as the calling injector lives. Call from a
   * component or service constructor; the tools are dropped when it is
   * destroyed.
   */
  expose(tools: AgentTool[], injector: Injector = inject(Injector)): void {
    const scope: Scope = {
      tools,
      parent: injector.get(EnvironmentInjector),
      env: null,
    };
    this.scopes.update((scopes) => [...scopes, scope]);
    if (this.enabled()) {
      this.register(scope);
    }
    injector.get(DestroyRef).onDestroy(() => {
      this.unregister(scope);
      this.scopes.update((scopes) => scopes.filter((s) => s !== scope));
    });
  }

  /** Contribute page details to `get_page_context` for the caller's lifetime. */
  describePage(
    describe: () => Record<string, unknown>,
    injector: Injector = inject(Injector),
  ): void {
    this.pageContext.set(describe);
    injector.get(DestroyRef).onDestroy(() => {
      if (this.pageContext() === describe) {
        this.pageContext.set(null);
      }
    });
  }

  /**
   * Ask the user before a consequential tool acts. Resolves false when they
   * decline, when the agent aborts, or when another request is already up.
   */
  confirm(
    title: string,
    detail: string | null,
    signal?: AbortSignal,
  ): Promise<boolean> {
    if (this.confirmation() || signal?.aborted) {
      return Promise.resolve(false);
    }
    return new Promise((resolve) => {
      const settle = (allowed: boolean): void => {
        if (this.confirmation()?.resolve !== settle) {
          return;
        }
        this.confirmation.set(null);
        signal?.removeEventListener("abort", onAbort);
        resolve(allowed);
      };
      const onAbort = (): void => settle(false);
      signal?.addEventListener("abort", onAbort, { once: true });
      this.confirmation.set({ title, detail, resolve: settle });
    });
  }

  private register(scope: Scope): void {
    if (scope.env || !this.supported) {
      return;
    }
    const env = createEnvironmentInjector([], scope.parent);
    scope.env = env;
    for (const tool of scope.tools) {
      const descriptor: WebMcpToolDescriptor<AgentSchema> = {
        ...tool,
        inputSchema: tool.inputSchema ?? NO_SCHEMA,
        execute: (args, client) => this.run(tool, args, client),
      };
      void declareExperimentalWebMcpTool(descriptor, env).catch((error) =>
        console.warn(`WebMCP: could not register ${tool.name}`, error),
      );
    }
  }

  private unregister(scope: Scope): void {
    scope.env?.destroy();
    scope.env = null;
  }

  private async run(
    tool: AgentTool,
    args: unknown,
    client: AgentClient | undefined,
  ): Promise<ToolResult> {
    this.running.update((n) => n + 1);
    const input =
      args && typeof args === "object" ? (args as Record<string, unknown>) : {};
    try {
      const result = await tool.execute(input, {
        signal: client?.signal ?? new AbortController().signal,
      });
      this.log(tool.name, summarize(result), result.isError !== true);
      return result;
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      this.log(tool.name, message, false);
      return fail(`${tool.name} failed: ${message}`);
    } finally {
      this.running.update((n) => n - 1);
    }
  }

  private log(tool: string, summary: string, ok: boolean): void {
    const entry = { at: new Date().toISOString(), tool, summary, ok };
    this.activity.update((items) => [entry, ...items].slice(0, 30));
  }
}

/**
 * The spec moved `modelContext` from `navigator` to `document`; either counts.
 * The typeof check guards against DOM clobbering (`<form id="modelContext">`).
 */
function hasModelContext(): boolean {
  if (typeof document === "undefined") {
    return false;
  }
  const candidates = [
    (document as { modelContext?: unknown }).modelContext,
    (navigator as { modelContext?: unknown }).modelContext,
  ];
  return candidates.some(
    (context) =>
      !!context &&
      typeof (context as { registerTool?: unknown }).registerTool ===
        "function",
  );
}

function storage(): Storage | null {
  try {
    return typeof localStorage === "undefined" ? null : localStorage;
  } catch {
    return null;
  }
}
