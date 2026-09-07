import { Signal } from "@angular/core";
import { PublishedArticle } from "../models";
import { AgentTool } from "./agent-access.service";
import { StepHeading, fail, json, parseStep, text } from "./agent-tools";

export interface GuideStep extends StepHeading {
  heading: HTMLElement;
  /** Everything from the heading to the next heading. */
  body: Element[];
  image: HTMLElement | null;
  caption: string;
}

/** What the article page gives its tools: the record and the rendered body. */
export interface ArticleGuideHost {
  detail: Signal<PublishedArticle | null>;
  bookmarked: Signal<boolean>;
  subscribed: Signal<boolean>;
  /** Root of the rendered Markdown, or null while loading. */
  bodyRoot(): HTMLElement | null;
  /** Step now in focus, 1-based, or null when no guide is running. */
  guideStep: Signal<number | null>;
  focusStep(step: GuideStep, total: number): void;
  endGuide(): void;
  closeImage(): void;
}

/** Read the steps out of the rendered body: `### Step n: Label` and what follows. */
export function collectSteps(root: HTMLElement | null): GuideStep[] {
  if (!root) {
    return [];
  }
  const steps: GuideStep[] = [];
  for (const heading of root.querySelectorAll<HTMLElement>("h2, h3")) {
    const parsed = parseStep(heading.textContent ?? "");
    if (!parsed) {
      continue;
    }
    const body: Element[] = [];
    let node = heading.nextElementSibling;
    while (node && !/^H[1-3]$/.test(node.tagName)) {
      body.push(node);
      node = node.nextElementSibling;
    }
    // Screenshots render inline, so they sit inside a paragraph; a bare
    // image is matched too. "Not available" placeholders are neither.
    const image =
      body
        .map((el) =>
          el.matches("button.img-zoom, img")
            ? (el as HTMLElement)
            : el.querySelector<HTMLElement>("button.img-zoom, img"),
        )
        .find((el): el is HTMLElement => el !== null) ?? null;
    const caption = body
      .filter((el) => el.tagName === "P")
      .map((el) => el.textContent?.trim() ?? "")
      .filter(Boolean)
      .join(" ");
    steps.push({ ...parsed, heading, body, image, caption });
  }
  return steps;
}

/**
 * Guide mode: an agent walks the reader through the article one step at a
 * time, scrolling to and highlighting each step, opening its screenshot on
 * request. Registered by the article page and dropped with it.
 */
export function articleTools(host: ArticleGuideHost): AgentTool[] {
  const steps = (): GuideStep[] => collectSteps(host.bodyRoot());
  const describe = (step: GuideStep) => ({
    step: step.number,
    label: step.label,
    instructions: step.caption,
    hasScreenshot: step.image !== null,
  });
  const go = (number: number): ReturnType<typeof text> => {
    const all = steps();
    const step = all.find((s) => s.number === number);
    if (!step) {
      return fail(
        all.length
          ? `This article has steps 1 to ${all.length}.`
          : "This article has no numbered steps.",
      );
    }
    host.focusStep(step, all.length);
    return json({
      ...describe(step),
      of: all.length,
      last: step === all.at(-1),
    });
  };
  const notLoaded = (): ReturnType<typeof fail> | null =>
    host.detail() ? null : fail("The article is still loading.");

  return [
    {
      name: "list_steps",
      description:
        "List the numbered steps of the open article with their instructions and whether each has a screenshot.",
      inputSchema: { type: "object", properties: {} },
      annotations: { readOnlyHint: true },
      execute: () => {
        const pending = notLoaded();
        if (pending) {
          return pending;
        }
        const article = host.detail();
        return json({
          article: article?.title,
          category: article?.category,
          steps: steps().map(describe),
        });
      },
    },
    {
      name: "go_to_step",
      description:
        "Scroll to a step of the open article and highlight it for the user. Starts guide mode, which shows 'Step n of N' with Previous and Next controls.",
      inputSchema: {
        type: "object",
        properties: {
          step: {
            type: "integer",
            minimum: 1,
            description: "1-based step number.",
          },
        },
        required: ["step"],
      },
      execute: ({ step }) => notLoaded() ?? go(Number(step)),
    },
    {
      name: "next_step",
      description:
        "Move the guide to the next step (or the first, when no step is in focus).",
      inputSchema: { type: "object", properties: {} },
      execute: () => notLoaded() ?? go((host.guideStep() ?? 0) + 1),
    },
    {
      name: "previous_step",
      description: "Move the guide back one step.",
      inputSchema: { type: "object", properties: {} },
      execute: () => {
        const current = host.guideStep();
        if (!current || current <= 1) {
          return fail("Already at the first step.");
        }
        return notLoaded() ?? go(current - 1);
      },
    },
    {
      name: "show_step_image",
      description:
        "Open the screenshot for a step at full size. Omit step to use the step in focus.",
      inputSchema: {
        type: "object",
        properties: {
          step: { type: "integer", minimum: 1 },
        },
      },
      execute: ({ step }) => {
        const pending = notLoaded();
        if (pending) {
          return pending;
        }
        const number = step === undefined ? host.guideStep() : Number(step);
        if (!number) {
          return fail("Say which step, or go to one first.");
        }
        const target = steps().find((s) => s.number === number);
        if (!target) {
          return fail(`There is no step ${number}.`);
        }
        if (!target.image) {
          return fail(`Step ${number} has no screenshot.`);
        }
        target.image.click();
        return text(
          `Showing the screenshot for step ${number}: ${target.label}.`,
        );
      },
    },
    {
      name: "close_image",
      description: "Close the full-size screenshot if one is open.",
      inputSchema: { type: "object", properties: {} },
      execute: () => {
        host.closeImage();
        return text("Closed the screenshot.");
      },
    },
    {
      name: "end_guide",
      description: "Leave guide mode and clear the step highlight.",
      inputSchema: { type: "object", properties: {} },
      execute: () => {
        host.endGuide();
        return text("Guide ended.");
      },
    },
  ];
}
