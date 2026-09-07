/**
 * Letting the on-device model act in the app. The same WebMCP tools the
 * pages offer to browser agents are offered to the assistant: when a
 * message reads like a request to do something, the model is asked, with a
 * constrained JSON reply, which tool fits and what its main argument is.
 * The app runs the tool (through the same logging and confirmations) and
 * the reply reports what happened.
 *
 * Small models are unreliable with nested arguments, so the contract is
 * deliberately flat: one tool name and one free-text argument, mapped onto
 * the tool's primary parameter here.
 */

/** The parts of a tool the router needs; mirrors AgentTool without Angular. */
export interface RoutableTool {
  name: string;
  description: string;
  inputSchema: {
    properties?: Readonly<
      Record<
        string,
        {
          type: "string" | "number" | "integer" | "boolean";
          description?: string;
          enum?: readonly string[];
        }
      >
    >;
    required?: readonly string[];
  };
}

export interface RoutedCall {
  tool: string;
  args: Record<string, unknown>;
}

/** Tools the assistant must never call on itself. */
const SELF = new Set(["ask_assistant"]);

/** Verbs that open a request for the app to do something. */
const ACTION_WORDS =
  /^(?:please\s+|can you\s+|could you\s+|would you\s+)?(?:open|show|go|take|jump|navigate|start|walk|guide|next|previous|back|filter|sort|search|find|list|save|bookmark|unsave|follow|unfollow|subscribe|set|switch|turn|change|toggle|mark|clear|close|read|request|ask for|update|rename|approve|deny|reject|publish|comment|leave|what am i|where am i|which page)\b/i;

/** Does this message read like something to do rather than something to know? */
export function looksLikeAction(text: string): boolean {
  const trimmed = text.trim();
  if (!trimmed) {
    return false;
  }
  if (ACTION_WORDS.test(trimmed)) {
    return true;
  }
  return /\b(?:step \d+|next step|previous step|dark mode|light mode|my (?:saved|profile|notifications))\b/i.test(
    trimmed,
  );
}

/** The tools the assistant may pick from. */
export function routable<T extends RoutableTool>(tools: readonly T[]): T[] {
  return tools.filter((tool) => !SELF.has(tool.name));
}

/** The parameter a lone argument maps onto: the first required, else the first. */
export function primaryParam(tool: RoutableTool): string | null {
  const names = Object.keys(tool.inputSchema.properties ?? {});
  if (names.length === 0) {
    return null;
  }
  const required = tool.inputSchema.required?.find((name) =>
    names.includes(name),
  );
  return required ?? names[0] ?? null;
}

/** Compact menu of tools for the router prompt. */
export function toolMenu(tools: readonly RoutableTool[]): string {
  return tools
    .map((tool) => {
      const primary = primaryParam(tool);
      const spec = primary ? tool.inputSchema.properties?.[primary] : undefined;
      const arg = primary
        ? ` (argument: ${primary}${spec?.enum ? `: ${spec.enum.join(" | ")}` : spec ? `, ${spec.type}` : ""})`
        : " (no argument)";
      return `- ${tool.name}${arg}: ${tool.description}`;
    })
    .join("\n");
}

/** The router's whole message. */
export function routePrompt(
  tools: readonly RoutableTool[],
  request: string,
): string {
  return [
    'You can operate this app for the user with the TOOLS below. Decide whether the REQUEST asks you to do something (pick the one tool that does it and its argument) or asks a question to answer from articles (tool "none").',
    "",
    "TOOLS",
    toolMenu(tools),
    "",
    "REQUEST",
    request,
    "",
    'Reply with JSON only: {"tool": "<tool name or none>", "argument": "<the argument value, or empty>"}',
  ].join("\n");
}

/** JSON schema the model's reply is constrained to. */
export function routeSchema(tools: readonly RoutableTool[]): object {
  return {
    type: "object",
    properties: {
      tool: { type: "string", enum: [...tools.map((t) => t.name), "none"] },
      argument: { type: "string" },
    },
    required: ["tool", "argument"],
    additionalProperties: false,
  };
}

/**
 * Turn the model's reply into a call, or null when it chose to answer.
 * Tolerates prose around the JSON and a tool named in the wrong case.
 */
export function parseRoute(
  raw: string,
  tools: readonly RoutableTool[],
): RoutedCall | null {
  const match = /\{[\s\S]*\}/.exec(raw);
  if (!match) {
    return null;
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(match[0]);
  } catch {
    return null;
  }
  if (typeof parsed !== "object" || parsed === null) {
    return null;
  }
  const data = parsed as Record<string, unknown>;
  const name = String(data["tool"] ?? "")
    .trim()
    .toLowerCase();
  if (!name || name === "none") {
    return null;
  }
  const tool = tools.find((t) => t.name.toLowerCase() === name);
  if (!tool) {
    return null;
  }
  const primary = primaryParam(tool);
  const argument =
    typeof data["argument"] === "string" ? data["argument"].trim() : "";
  if (!primary || !argument) {
    return { tool: tool.name, args: {} };
  }
  const spec = tool.inputSchema.properties?.[primary];
  return { tool: tool.name, args: { [primary]: coerce(argument, spec?.type) } };
}

function coerce(
  value: string,
  type: "string" | "number" | "integer" | "boolean" | undefined,
): unknown {
  if (type === "integer" || type === "number") {
    const digits = /-?\d+(?:\.\d+)?/.exec(value);
    return digits ? Number(digits[0]) : value;
  }
  if (type === "boolean") {
    return !/^(?:false|no|off|0|un)/i.test(value);
  }
  return value;
}

/** A short label for the chat: "Ran open_article". */
export function actionLabel(call: RoutedCall): string {
  const value = Object.values(call.args)[0];
  const arg =
    value === undefined || value === ""
      ? ""
      : ` · ${String(value).slice(0, 40)}`;
  return `${call.tool.replaceAll("_", " ")}${arg}`;
}
