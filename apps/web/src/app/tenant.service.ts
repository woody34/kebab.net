import {
  DestroyRef,
  Service,
  computed,
  effect,
  inject,
  signal,
} from "@angular/core";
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
  logoUrl?: string | null;
  docIdPrefix: string;
  supportContact?: string;
  theme: { light: ThemeTokens; dark: ThemeTokens };
  companyName: string;
  knowledgeBaseNavTitle: string;
  reviewNavTitle: string;
  feedbackNavTitle: string;
  settingsNavTitle: string;
  controlNavTitle: string;
  signOutTitle: string;
  notificationsTitle: string;
  notificationsEmpty: string;
  notificationsMarkAll: string;
  notificationsViewAll: string;
  knowledgeBaseTitle: string;
  knowledgeBaseLede: string;
  reviewTitle: string;
  reviewLede: string;
  feedbackTitle: string;
  feedbackLede: string;
  settingsTitle: string;
  settingsLede: string;
  showKnowledgeBaseNav: boolean;
  showSideNav: boolean;
  showSaved: boolean;
  showSearch: boolean;
  showStale: boolean;
}

/**
 * The copy a tenant may override from the Control page, and the listing
 * flags. The Control form, its save payload, and the overlay type are all
 * derived from these two lists, so a new key is added in exactly one place.
 */
export const COPY_KEYS = [
  "companyName",
  "knowledgeBaseNavTitle",
  "reviewNavTitle",
  "feedbackNavTitle",
  "settingsNavTitle",
  "controlNavTitle",
  "signOutTitle",
  "notificationsTitle",
  "notificationsEmpty",
  "notificationsMarkAll",
  "notificationsViewAll",
  "knowledgeBaseTitle",
  "knowledgeBaseLede",
  "reviewTitle",
  "reviewLede",
  "feedbackTitle",
  "feedbackLede",
  "settingsTitle",
  "settingsLede",
] as const satisfies readonly (keyof TenantConfig)[];

export const FLAG_KEYS = [
  "showKnowledgeBaseNav",
  "showSideNav",
  "showSaved",
  "showSearch",
  "showStale",
] as const satisfies readonly (keyof TenantConfig)[];

export type CopyKey = (typeof COPY_KEYS)[number];
export type FlagKey = (typeof FLAG_KEYS)[number];

/** A tenant's overrides; null or absent means "follow the product copy". */
export type AppearanceOverlay = { [K in CopyKey]?: string | null } & {
  [K in FlagKey]?: boolean | null;
} & { logoObjectKey?: string | null };

/** GET/PUT /api/control/appearance */
export interface AppearanceEditor {
  overlay: AppearanceOverlay;
  resolved: Record<string, unknown>;
}

export type ThemeMode = "light" | "dark" | "system";

const MODE_KEY = "kebab.theme";

export const BRANDING_DEFAULTS: Omit<
  TenantConfig,
  "theme" | "docIdPrefix" | "supportContact"
> = {
  appTitle: "Knowledge Base",
  logoText: "Knowledge Base",
  logoUrl: null,
  companyName: "Knowledge Base",
  knowledgeBaseNavTitle: "Knowledge Base",
  reviewNavTitle: "Review",
  feedbackNavTitle: "Feedback",
  settingsNavTitle: "Settings",
  controlNavTitle: "Control",
  signOutTitle: "Sign out",
  notificationsTitle: "Notifications",
  notificationsEmpty: "No notifications.",
  notificationsMarkAll: "Mark all read",
  notificationsViewAll: "View all notifications",
  knowledgeBaseTitle: "Articles",
  knowledgeBaseLede: "Verified step-by-step guides.",
  reviewTitle: "Review queue",
  reviewLede: "Revisions waiting on a human decision.",
  feedbackTitle: "Feedback",
  feedbackLede: "Reader comments and article requests.",
  settingsTitle: "Settings",
  settingsLede:
    "Your reviewer identity and how the knowledge base looks for you.",
  showKnowledgeBaseNav: true,
  showSideNav: true,
  showSaved: true,
  showSearch: true,
  showStale: true,
};

@Service()
export class TenantStore {
  private readonly http = inject(HttpClient);

  readonly config = signal<TenantConfig | null>(null);
  readonly mode = signal<ThemeMode>(storedMode());
  private readonly prefersDark = signal(
    window.matchMedia("(prefers-color-scheme: dark)").matches,
  );

  readonly copy = computed(() => {
    const config = this.config();
    return { ...BRANDING_DEFAULTS, ...config };
  });

  /** Resolved theme: the explicit choice, else the OS preference. */
  readonly dark = computed(
    () =>
      this.mode() === "dark" ||
      (this.mode() === "system" && this.prefersDark()),
  );

  constructor() {
    const media = window.matchMedia("(prefers-color-scheme: dark)");
    const onChange = (event: MediaQueryListEvent) =>
      this.prefersDark.set(event.matches);
    media.addEventListener("change", onChange);
    inject(DestroyRef).onDestroy(() =>
      media.removeEventListener("change", onChange),
    );

    void this.reload();

    effect(() => {
      const dark = this.dark();
      const root = document.documentElement;
      // The stylesheet carries the full light and dark glass palettes; the
      // attribute is what switches them, so it applies before config.json
      // resolves and even when it never does.
      root.dataset["theme"] = dark ? "dark" : "light";
      const config = this.config();
      if (!config) {
        return;
      }
      const palette = dark ? config.theme.dark : config.theme.light;
      for (const [token, value] of Object.entries(palette)) {
        if (typeof value === "string") {
          root.style.setProperty(cssVariable(token), value);
        }
      }
    });
  }

  reload(): Promise<void> {
    return new Promise((resolve) => {
      this.http.get<TenantConfig>("/config.json").subscribe({
        next: (config) => {
          this.config.set(config);
          resolve();
        },
        error: () => resolve(),
      });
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
