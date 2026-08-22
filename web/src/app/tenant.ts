import { Injectable, signal } from "@angular/core";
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

@Injectable({ providedIn: "root" })
export class TenantStore {
  readonly config = signal<TenantConfig | null>(null);
  readonly mode = signal<"light" | "dark" | "system">("system");

  constructor(private readonly http: HttpClient) {
    this.http.get<TenantConfig>("/config.json").subscribe((config) => {
      this.config.set(config);
      this.apply();
    });
    window
      .matchMedia("(prefers-color-scheme: dark)")
      .addEventListener("change", () => this.apply());
  }

  choose(mode: "light" | "dark" | "system"): void {
    this.mode.set(mode);
    this.apply();
  }

  setTheme(mode: "light" | "dark" | "system"): void {
    this.choose(mode);
  }

  private apply(): void {
    const config = this.config();
    if (!config) {
      return;
    }
    const prefersDark = window.matchMedia(
      "(prefers-color-scheme: dark)",
    ).matches;
    const palette =
      this.mode() === "dark" || (this.mode() === "system" && prefersDark)
        ? config.theme.dark
        : config.theme.light;
    const root = document.documentElement;
    const entries: [string, string][] = [
      ["--kb-bg", palette.bg],
      ["--kb-card", palette.card],
      ["--kb-line", palette.line],
      ["--kb-line-soft", palette.lineSoft],
      ["--kb-line-strong", palette.lineStrong],
      ["--kb-ink", palette.ink],
      ["--kb-body", palette.body],
      ["--kb-ink2", palette.ink2],
      ["--kb-muted", palette.muted],
      ["--kb-accent", palette.accent],
      ["--kb-accent-ink", palette.accentInk],
      ["--kb-accent-hover", palette.accentHover],
      ["--kb-link", palette.link],
      ["--kb-tint", palette.tint],
      ["--kb-hover", palette.hover],
      ["--kb-stripe-a", palette.stripeA],
      ["--kb-stripe-b", palette.stripeB],
      ["--kb-stripe-c", palette.stripeC],
      ["--kb-stripe-d", palette.stripeD],
      ["--kb-chip-review-ink", palette.chipReviewInk],
      ["--kb-amber", palette.amber],
      ["--kb-magenta", palette.magenta],
      ["--kb-overlay", palette.overlay],
      ["--kb-chrome", palette.chrome],
      ["--kb-chrome-ink", palette.chromeInk],
    ];
    for (const [name, value] of entries) {
      root.style.setProperty(name, value);
    }
  }
}
