import { DestroyRef, Injectable, effect, inject, signal } from "@angular/core";
import { HttpClient } from "@angular/common/http";

export interface ThemeTokens {
  bg: string;
  card: string;
  line: string;
  lineSoft: string;
  lineStrong: string;
  ink: string;
  body: string;
  ink2: string;
  muted: string;
  accent: string;
  accentInk: string;
  accentHover: string;
  link: string;
  tint: string;
  hover: string;
  stripeA: string;
  stripeB: string;
  stripeC: string;
  stripeD: string;
  chipReviewInk: string;
  amber: string;
  magenta: string;
  overlay: string;
  chrome: string;
  chromeInk: string;
}

export interface TenantConfig {
  appTitle: string;
  logoText: string;
  docIdPrefix: string;
  supportContact?: string;
  theme: { light: ThemeTokens; dark: ThemeTokens };
}

export type ThemeMode = "light" | "dark" | "system";

const MODE_KEY = "kebab.theme";

@Injectable({ providedIn: "root" })
export class TenantStore {
  private readonly http = inject(HttpClient);

  readonly config = signal<TenantConfig | null>(null);
  readonly mode = signal<ThemeMode>(storedMode());
  private readonly prefersDark = signal(
    window.matchMedia("(prefers-color-scheme: dark)").matches,
  );

  constructor() {
    const media = window.matchMedia("(prefers-color-scheme: dark)");
    const onChange = (event: MediaQueryListEvent) =>
      this.prefersDark.set(event.matches);
    media.addEventListener("change", onChange);
    inject(DestroyRef).onDestroy(() =>
      media.removeEventListener("change", onChange),
    );

    this.http.get<TenantConfig>("/config.json").subscribe({
      next: (config) => this.config.set(config),
      // The stylesheet ships fallback tokens; a missing config keeps them.
      error: () => undefined,
    });

    effect(() => {
      const config = this.config();
      if (!config) {
        return;
      }
      const dark =
        this.mode() === "dark" ||
        (this.mode() === "system" && this.prefersDark());
      const palette = dark ? config.theme.dark : config.theme.light;
      const root = document.documentElement;
      for (const [token, value] of Object.entries(palette)) {
        if (typeof value === "string") {
          root.style.setProperty(cssVariable(token), value);
        }
      }
    });
  }

  choose(mode: ThemeMode): void {
    localStorage.setItem(MODE_KEY, mode);
    this.mode.set(mode);
  }
}

function storedMode(): ThemeMode {
  const stored = localStorage.getItem(MODE_KEY);
  return stored === "light" || stored === "dark" ? stored : "system";
}

function cssVariable(token: string): string {
  return `--kb-${token.replace(/[A-Z]/g, (letter) => `-${letter.toLowerCase()}`)}`;
}
