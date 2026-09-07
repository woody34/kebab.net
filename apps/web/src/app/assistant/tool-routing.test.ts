import assert from "node:assert/strict";
import { test } from "node:test";
import {
  actionLabel,
  looksLikeAction,
  parseRoute,
  primaryParam,
  routable,
  routePrompt,
  routeSchema,
} from "./tool-routing.ts";

const tools = [
  {
    name: "open_article",
    description: "Open an article by slug or title.",
    inputSchema: {
      properties: { article: { type: "string" as const } },
      required: ["article"],
    },
  },
  {
    name: "go_to_step",
    description: "Scroll to a step.",
    inputSchema: {
      properties: {
        step: { type: "integer" as const, description: "1-based" },
      },
      required: ["step"],
    },
  },
  {
    name: "set_theme",
    description: "Switch theme.",
    inputSchema: {
      properties: {
        mode: { type: "string" as const, enum: ["light", "dark", "system"] },
      },
      required: ["mode"],
    },
  },
  {
    name: "follow_category",
    description: "Follow a category.",
    inputSchema: {
      properties: {
        category: { type: "string" as const },
        follow: { type: "boolean" as const },
      },
      required: ["category"],
    },
  },
  {
    name: "list_notifications",
    description: "List notifications.",
    inputSchema: { properties: {} },
  },
  { name: "ask_assistant", description: "Recursion.", inputSchema: {} },
];

test("looksLikeAction separates requests from questions", () => {
  assert.equal(looksLikeAction("Open the article about facilities"), true);
  assert.equal(looksLikeAction("please take me to step 3"), true);
  assert.equal(looksLikeAction("switch to dark mode"), true);
  assert.equal(looksLikeAction("How do I renew a provider license?"), false);
  assert.equal(looksLikeAction("What does a stale badge mean"), false);
  assert.equal(looksLikeAction(""), false);
});

test("routable drops the assistant's own tool", () => {
  assert.deepEqual(
    routable(tools).map((t) => t.name),
    [
      "open_article",
      "go_to_step",
      "set_theme",
      "follow_category",
      "list_notifications",
    ],
  );
});

test("primaryParam prefers the first required parameter", () => {
  assert.equal(primaryParam(tools[3]!), "category");
  assert.equal(primaryParam(tools[4]!), null);
});

test("the prompt lists tools with their argument and the schema names them", () => {
  const prompt = routePrompt(routable(tools), "open facilities");
  assert.match(prompt, /- open_article \(argument: article, string\)/);
  assert.match(
    prompt,
    /- set_theme \(argument: mode: light \| dark \| system\)/,
  );
  assert.match(prompt, /- list_notifications \(no argument\)/);
  assert.match(prompt, /REQUEST\nopen facilities/);
  const schema = routeSchema(routable(tools)) as {
    properties: { tool: { enum: string[] } };
  };
  assert.deepEqual(schema.properties.tool.enum.at(-1), "none");
  assert.equal(schema.properties.tool.enum.includes("ask_assistant"), false);
});

test("parseRoute maps the argument onto the primary parameter with its type", () => {
  assert.deepEqual(
    parseRoute(
      '{"tool":"open_article","argument":"Renew a provider license"}',
      tools,
    ),
    { tool: "open_article", args: { article: "Renew a provider license" } },
  );
  assert.deepEqual(
    parseRoute('{"tool":"go_to_step","argument":"step 3"}', tools),
    {
      tool: "go_to_step",
      args: { step: 3 },
    },
  );
  assert.deepEqual(
    parseRoute('Sure: {"tool": "Set_Theme", "argument": "dark"}', tools),
    {
      tool: "set_theme",
      args: { mode: "dark" },
    },
  );
  assert.deepEqual(
    parseRoute('{"tool":"list_notifications","argument":""}', tools),
    {
      tool: "list_notifications",
      args: {},
    },
  );
});

test("parseRoute returns null for none, unknown tools, and junk", () => {
  assert.equal(parseRoute('{"tool":"none","argument":""}', tools), null);
  assert.equal(
    parseRoute('{"tool":"delete_everything","argument":"x"}', tools),
    null,
  );
  assert.equal(parseRoute("I would open the article for you.", tools), null);
  assert.equal(
    parseRoute('{"tool":"ask_assistant","argument":"hi"}', routable(tools)),
    null,
  );
});

test("actionLabel is short and readable", () => {
  assert.equal(
    actionLabel({
      tool: "open_article",
      args: { article: "Renew a provider license" },
    }),
    "open article · Renew a provider license",
  );
  assert.equal(
    actionLabel({ tool: "list_notifications", args: {} }),
    "list notifications",
  );
});
