import assert from "node:assert/strict";
import { test } from "node:test";
import {
  looksUncovered,
  normalizeSteps,
  tidyTranscript,
} from "./answer-format.ts";

test("breaks an inline run of numbered steps onto separate lines", () => {
  assert.equal(
    normalizeSteps(
      'To create a binder, follow these steps: 1. Open the dashboard. 2. Click "Create" to start. 3. Save it.',
    ),
    'To create a binder, follow these steps:\n1. Open the dashboard.\n2. Click "Create" to start.\n3. Save it.',
  );
});

test("leaves numbers that are not a counting run alone", () => {
  const prose = "Version 2. was released in 2024. Costs 5. dollars";
  assert.equal(normalizeSteps(prose), prose);
  assert.equal(normalizeSteps("Only 1. step here"), "Only 1. step here");
});

test("keeps lists that are already one step per line", () => {
  const list = "Steps:\n1. First\n2. Second";
  assert.equal(normalizeSteps(list), list);
});

test("tidies a spoken transcript into a question", () => {
  assert.equal(
    tidyTranscript("how do i create a binder question mark"),
    "How do i create a binder?",
  );
  assert.equal(tidyTranscript("  reset   password "), "Reset password");
  assert.equal(tidyTranscript(""), "");
});

test("spots an answer that says the knowledge base does not cover it", () => {
  assert.equal(
    looksUncovered(
      'The articles do not cover payroll. The closest is "Export a report".',
      3,
    ),
    true,
  );
  assert.equal(
    looksUncovered("This isn't covered by the knowledge base.", 2),
    true,
  );
  assert.equal(
    looksUncovered("I couldn't find an article about that.", 1),
    true,
  );
  assert.equal(looksUncovered("Anything at all", 0), true);
});

test("does not flag a normal grounded answer", () => {
  assert.equal(
    looksUncovered(
      "Open **Reports**, then choose a range. It does not include drafts.",
      2,
    ),
    false,
  );
  assert.equal(
    looksUncovered("1. Open **Contracts**.\n2. Click **Export**.", 2),
    false,
  );
});
