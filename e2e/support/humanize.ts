import type { Locator, Page } from "@playwright/test";

declare global {
  interface Window {
    __kebabPointer?: boolean;
  }
}

/**
 * Capture-time pointer, typing, and scroll — the same approach as Loki's
 * clio-docs-e2e: a visible compact cursor (Argo house style: no pulse, one
 * click ripple), Bezier mouse paths, sequential keys, and wheel scrolling.
 * Teleport clicks and fill() are reserved for seed / non-docs helpers.
 */

export type Point = { x: number; y: number };
export type Box = { x: number; y: number; width: number; height: number };

const POINTER_ATTR = "data-kebab-pointer";
const TYPE_DELAY_MS = 60;
const CLICK_DWELL_MS = 120;
const SEED = 0x6b656261;

type PageMotion = {
  at: Point;
  rand: () => number;
};

const motion = new WeakMap<Page, PageMotion>();

export function capturingDocs(): boolean {
  return process.env.CAPTURE_DOCS === "1";
}

export function mulberry32(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a += 0x6d2b79f5;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

export function lerp(a: number, b: number, t: number): number {
  return a + (b - a) * t;
}

export function easeInOutCubic(t: number): number {
  return t < 0.5 ? 4 * t * t * t : 1 - (-2 * t + 2) ** 3 / 2;
}

export function cubicBezier(p0: Point, p1: Point, p2: Point, p3: Point, t: number): Point {
  const u = 1 - t;
  const tt = t * t;
  const uu = u * u;
  return {
    x: uu * u * p0.x + 3 * uu * t * p1.x + 3 * u * tt * p2.x + tt * t * p3.x,
    y: uu * u * p0.y + 3 * uu * t * p1.y + 3 * u * tt * p2.y + tt * t * p3.y,
  };
}

/** Sample a curved pointer path. Longer moves get more points and a bigger bulge. */
export function pointerPath(from: Point, to: Point, rand: () => number): Point[] {
  const dx = to.x - from.x;
  const dy = to.y - from.y;
  const dist = Math.hypot(dx, dy);
  if (dist < 2) {
    return [from, to];
  }
  const durationMs = Math.min(900, 180 + dist * 0.55);
  const steps = Math.max(8, Math.round(durationMs / 16));
  const nx = dist === 0 ? 0 : -dy / dist;
  const ny = dist === 0 ? 0 : dx / dist;
  const side = rand() < 0.5 ? -1 : 1;
  const bulge = (0.16 + rand() * 0.28) * dist * side;
  const c1t = 0.28 + rand() * 0.12;
  const c2t = 0.58 + rand() * 0.14;
  const c1: Point = {
    x: from.x + dx * c1t + nx * bulge,
    y: from.y + dy * c1t + ny * bulge,
  };
  const c2: Point = {
    x: from.x + dx * c2t + nx * bulge * 0.45,
    y: from.y + dy * c2t + ny * bulge * 0.45,
  };
  const points: Point[] = [];
  for (let i = 0; i <= steps; i += 1) {
    const t = easeInOutCubic(i / steps);
    points.push(cubicBezier(from, c1, c2, to, t));
  }
  points[0] = from;
  points[points.length - 1] = to;
  return points;
}

export function targetPoint(box: Box, rand: () => number): Point {
  const padX = Math.min(14, Math.max(2, box.width * 0.22));
  const padY = Math.min(10, Math.max(2, box.height * 0.22));
  const spanX = Math.max(1, box.width - padX * 2);
  const spanY = Math.max(1, box.height - padY * 2);
  return {
    x: box.x + padX + rand() * spanX,
    y: box.y + padY + rand() * spanY,
  };
}

function state(page: Page): PageMotion {
  let current = motion.get(page);
  if (!current) {
    current = { at: { x: 0, y: 0 }, rand: mulberry32(SEED) };
    motion.set(page, current);
  }
  return current;
}

function pause(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

export async function moveTo(page: Page, to: Point): Promise<void> {
  const current = state(page);
  const path = pointerPath(current.at, to, current.rand);
  for (const point of path) {
    await page.mouse.move(point.x, point.y);
  }
  current.at = to;
}

export async function scrollIntoView(locator: Locator): Promise<void> {
  const page = locator.page();
  await locator.waitFor({ state: "visible" });
  const viewport = page.viewportSize();
  if (viewport) {
    const rest = state(page);
    if (rest.at.x < 8 && rest.at.y < 8) {
      await moveTo(page, {
        x: viewport.width * 0.45,
        y: viewport.height * 0.4,
      });
    }
  }
  for (let i = 0; i < 24; i += 1) {
    const box = await locator.boundingBox();
    if (!box || !viewport) {
      break;
    }
    const top = 96;
    const bottom = viewport.height - 48;
    const visible = box.y >= top && box.y + box.height <= bottom;
    if (visible) {
      return;
    }
    const overshoot =
      box.y < top ? box.y - top - 36 : box.y + box.height - bottom + 36;
    await page.mouse.wheel(0, Math.max(-280, Math.min(280, overshoot)));
    await pause(40);
  }
  await locator.scrollIntoViewIfNeeded();
}

export async function click(locator: Locator): Promise<void> {
  const page = locator.page();
  await scrollIntoView(locator);
  await locator.click({ trial: true });
  const box = await locator.boundingBox();
  if (!box) {
    await locator.click();
    return;
  }
  const to = targetPoint(box, state(page).rand);
  await moveTo(page, to);
  await pause(CLICK_DWELL_MS);
  // Playwright's click does actionability and hits the same point we walked to.
  // Raw mouse.down/up missed Angular buttons when the path ended on padding.
  await locator.click({
    position: {
      x: Math.max(1, Math.min(box.width - 1, to.x - box.x)),
      y: Math.max(1, Math.min(box.height - 1, to.y - box.y)),
    },
  });
}

export async function fill(locator: Locator, value: string): Promise<void> {
  await click(locator);
  await locator.press("ControlOrMeta+A");
  if (value.length === 0) {
    await locator.press("Backspace");
    await setNativeValue(locator, "");
    return;
  }
  await locator.pressSequentially(value, { delay: TYPE_DELAY_MS });
  // Sequential keys are for the video. Native setter keeps Angular `[value]`
  // + `(input)` signals in sync, which Playwright fill() often skipped.
  await setNativeValue(locator, value);
}

export async function press(page: Page, key: string): Promise<void> {
  await pause(80);
  await page.keyboard.press(key);
}

export async function installPointer(page: Page): Promise<void> {
  if (!capturingDocs()) {
    return;
  }
  await page.addInitScript(pointerBootstrap);
  await page.evaluate(pointerBootstrap);
}

export async function hidePointer(page: Page): Promise<void> {
  try {
    await page.evaluate((attr) => {
      document.documentElement.setAttribute("data-kebab-shot", "1");
      for (const node of document.querySelectorAll(`[${attr}]`)) {
        (node as HTMLElement).style.visibility = "hidden";
      }
    }, POINTER_ATTR);
  } catch {
    // Page may be closed or still about:blank.
  }
}

export async function showPointer(page: Page): Promise<void> {
  try {
    await page.evaluate((attr) => {
      document.documentElement.removeAttribute("data-kebab-shot");
      for (const node of document.querySelectorAll(`[${attr}]`)) {
        (node as HTMLElement).style.visibility = "";
      }
    }, POINTER_ATTR);
  } catch {
    // Page may be closed.
  }
}

export const human = {
  click,
  fill,
  press,
  scrollIntoView,
  moveTo,
  installPointer,
};

async function setNativeValue(locator: Locator, value: string): Promise<void> {
  await locator.evaluate((el, next) => {
    const proto =
      el instanceof HTMLTextAreaElement
        ? window.HTMLTextAreaElement.prototype
        : window.HTMLInputElement.prototype;
    const setter = Object.getOwnPropertyDescriptor(proto, "value")?.set;
    setter?.call(el, next);
    el.dispatchEvent(new Event("input", { bubbles: true }));
    el.dispatchEvent(new Event("change", { bubbles: true }));
  }, value);
}

/** Plain JS: Playwright serializes this into addInitScript / evaluate. */
function pointerBootstrap() {
  const attr = "data-kebab-pointer";
  const w = window;
  if (w.__kebabPointer) {
    return;
  }
  w.__kebabPointer = true;

  const color = "#3b82f6";
  const style = document.createElement("style");
  style.setAttribute(attr, "style");
  style.textContent =
    "@keyframes kebab-pointer-ripple {" +
    "0% { transform: translate(-50%, -50%) scale(1); opacity: 0.45; }" +
    "100% { transform: translate(-50%, -50%) scale(2.6); opacity: 0; }" +
    "}" +
    "html[data-kebab-shot] [" +
    attr +
    "] { visibility: hidden !important; }";
  (document.head || document.documentElement).append(style);

  const dot = document.createElement("div");
  dot.setAttribute(attr, "dot");
  dot.style.cssText =
    "position: fixed; z-index: 2147483646; pointer-events: none;" +
    "width: 14px; height: 14px; border-radius: 50%;" +
    "background: rgba(21, 62, 105, 0.82);" +
    "border: 2px solid #fff;" +
    "box-shadow: 0 0 0 2px " +
    color +
    "99, 0 1px 4px rgba(0,0,0,0.35);" +
    "transform: translate(-50%, -50%);" +
    "left: -80px; top: -80px;";
  (document.body || document.documentElement).append(dot);

  document.addEventListener(
    "mousemove",
    function (event) {
      dot.style.left = event.clientX + "px";
      dot.style.top = event.clientY + "px";
    },
    true,
  );
  document.addEventListener(
    "mousedown",
    function () {
      dot.style.background = "rgba(21, 62, 105, 0.95)";
      dot.style.width = "12px";
      dot.style.height = "12px";
    },
    true,
  );
  document.addEventListener(
    "mouseup",
    function () {
      dot.style.background = "rgba(21, 62, 105, 0.82)";
      dot.style.width = "14px";
      dot.style.height = "14px";
    },
    true,
  );
  document.addEventListener(
    "click",
    function (event) {
      const ripple = document.createElement("div");
      ripple.setAttribute(attr, "ripple");
      ripple.style.cssText =
        "position: fixed; z-index: 2147483645; pointer-events: none;" +
        "width: 22px; height: 22px; border-radius: 50%;" +
        "border: 2px solid " +
        color +
        ";" +
        "left: " +
        event.clientX +
        "px; top: " +
        event.clientY +
        "px;" +
        "transform: translate(-50%, -50%);" +
        "animation: kebab-pointer-ripple 0.4s ease-out forwards;";
      (document.body || document.documentElement).append(ripple);
      window.setTimeout(function () {
        ripple.remove();
      }, 420);
    },
    true,
  );
}
