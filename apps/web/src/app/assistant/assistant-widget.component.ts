import {
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  injectAsync,
  onIdle,
  signal,
  untracked,
  viewChild,
} from "@angular/core";
import { RouterLink } from "@angular/router";
import { ArticlesStore } from "../articles.service";
import { renderSafe } from "../markdown/safe-markdown";
import { normalizeSteps, tidyTranscript } from "./answer-format";
import { relativeWhen } from "../models";
import { Presence } from "../shared/presence";
import type { AssistantStore } from "./assistant-store.service";
import {
  KeyHintDirective,
  Shortcuts,
  isEditable,
} from "../shared/key-hint.directive";
import { AssistantDock } from "./assistant-dock.service";
import { DismissableDirective } from "../shared/dismissable.directive";
import { FocusTrapDirective } from "../shared/focus-trap.directive";

/**
 * The assistant dock, bottom right. It is absent in every browser without an
 * on-device model. Where one exists the dock starts as a single opt-in
 * button, because loading the agent can mean a multi-gigabyte download that
 * nobody should trigger by visiting a page. Once loaded it becomes a chat
 * bubble, and the bubble opens the conversation panel.
 */
@Component({
  selector: "kb-assistant",
  host: { "(document:keydown)": "onDocumentKeydown($event)" },
  imports: [
    RouterLink,
    KeyHintDirective,
    DismissableDirective,
    FocusTrapDirective,
  ],
  template: `
    @if (store(); as assistant) {
      @if (assistant.phase() !== "unsupported") {
        <div class="assistant-dock">
          @if (panel.mounted()) {
            <section
              class="assistant-panel"
              [class.closing]="panel.closing()"
              role="dialog"
              aria-label="Knowledge base assistant"
              [kbDismissable]="panel"
              [dismissIgnore]="hostElement"
              focusFirst=".assistant-ask input, input"
              kbFocusTrap
            >
              <header class="assistant-head">
                <span class="assistant-title">
                  <svg
                    aria-hidden="true"
                    width="16"
                    height="16"
                    viewBox="0 0 24 24"
                    fill="currentColor"
                  >
                    <path
                      d="M12 2.5 13.7 8 19 9.7 13.7 11.4 12 17 10.3 11.4 5 9.7 10.3 8z"
                    />
                    <path
                      d="M18.5 14.5 19.4 17 22 17.9 19.4 18.8 18.5 21.4 17.6 18.8 15 17.9 17.6 17z"
                    />
                  </svg>
                  <strong>Assistant</strong>
                  <small>on this device</small>
                </span>
                <span class="assistant-head-actions">
                  @if (assistant.turns().length > 0 && view() === "chat") {
                    <button
                      type="button"
                      class="linkish"
                      [disabled]="assistant.busy()"
                      (click)="newChat()"
                    >
                      New chat
                    </button>
                  }
                  <button
                    type="button"
                    class="icon-btn"
                    [class.is-on]="view() === 'history'"
                    [attr.aria-pressed]="view() === 'history'"
                    aria-label="Chat history"
                    title="Chat history"
                    (click)="toggleHistory()"
                  >
                    <svg
                      aria-hidden="true"
                      width="16"
                      height="16"
                      viewBox="0 0 24 24"
                      fill="none"
                      stroke="currentColor"
                      stroke-width="2"
                      stroke-linecap="round"
                      stroke-linejoin="round"
                    >
                      <path d="M3 12a9 9 0 1 0 3-6.7" />
                      <path d="M3 4v5h5" />
                      <path d="M12 7v5l3 2" />
                    </svg>
                  </button>
                  <button
                    type="button"
                    class="icon-btn"
                    aria-label="Close the assistant"
                    (click)="close()"
                  >
                    <svg
                      aria-hidden="true"
                      width="16"
                      height="16"
                      viewBox="0 0 24 24"
                      fill="none"
                      stroke="currentColor"
                      stroke-width="2"
                      stroke-linecap="round"
                    >
                      <path d="M6 6l12 12M18 6L6 18" />
                    </svg>
                  </button>
                </span>
              </header>

              @if (view() === "history") {
                <div class="assistant-history">
                  <div class="assistant-history-head">
                    <span>Chats</span>
                    <button
                      type="button"
                      class="linkish"
                      [disabled]="assistant.busy()"
                      (click)="newChat()"
                    >
                      New chat
                    </button>
                  </div>
                  @if (assistant.history().length === 0) {
                    <p class="assistant-empty">
                      No saved chats yet. Conversations are kept in this browser
                      for your account.
                    </p>
                  } @else {
                    @for (chat of assistant.history(); track chat.id) {
                      <div
                        class="assistant-chat-row"
                        [class.current]="chat.id === assistant.activeChatId()"
                      >
                        <button
                          type="button"
                          class="assistant-chat-open"
                          [disabled]="assistant.busy()"
                          (click)="openChat(chat.id)"
                        >
                          <span class="assistant-chat-title">{{
                            chat.title
                          }}</span>
                          <span class="assistant-chat-time">
                            {{ relativeWhen(chat.updatedAt) }}
                          </span>
                        </button>
                        <button
                          type="button"
                          class="assistant-chat-delete"
                          [attr.aria-label]="'Delete chat: ' + chat.title"
                          (click)="assistant.remove(chat.id)"
                        >
                          <svg
                            aria-hidden="true"
                            width="14"
                            height="14"
                            viewBox="0 0 24 24"
                            fill="none"
                            stroke="currentColor"
                            stroke-width="2.2"
                            stroke-linecap="round"
                          >
                            <path d="M6 6l12 12M18 6L6 18" />
                          </svg>
                        </button>
                      </div>
                    }
                  }
                </div>
              } @else {
                <div #log class="assistant-log" aria-live="polite">
                  @if (assistant.turns().length === 0) {
                    <div class="assistant-intro">
                      <p>
                        Ask a question and I'll answer from the published
                        articles, with links to the ones I used. Everything runs
                        in your browser.
                      </p>
                      @if (suggestions().length) {
                        <p class="assistant-try">Try asking</p>
                        <div class="assistant-suggest">
                          @for (question of suggestions(); track question) {
                            <button
                              type="button"
                              class="assistant-suggestion"
                              [disabled]="assistant.busy()"
                              (click)="askSuggestion(question)"
                            >
                              {{ question }}
                            </button>
                          }
                        </div>
                      }
                    </div>
                  }
                  @for (turn of assistant.turns(); track turn.id) {
                    <p class="assistant-ask">{{ turn.question }}</p>
                    <div
                      class="assistant-reply"
                      [class.failed]="turn.state() === 'failed'"
                      [class.stopped]="turn.state() === 'stopped'"
                      [class.streaming]="turn.state() === 'streaming'"
                    >
                      <span class="assistant-mark" aria-hidden="true">
                        <svg
                          width="12"
                          height="12"
                          viewBox="0 0 24 24"
                          fill="currentColor"
                        >
                          <path
                            d="M12 2.5 13.7 8 19 9.7 13.7 11.4 12 17 10.3 11.4 5 9.7 10.3 8z"
                          />
                        </svg>
                      </span>
                      <div class="assistant-body">
                        @if (turn.action(); as action) {
                          <span
                            class="assistant-action"
                            [class.failed]="!action.ok"
                            role="status"
                          >
                            <svg
                              aria-hidden="true"
                              width="12"
                              height="12"
                              viewBox="0 0 24 24"
                              fill="none"
                              stroke="currentColor"
                              stroke-width="2.4"
                              stroke-linecap="round"
                              stroke-linejoin="round"
                            >
                              <path d="M13 2 4 14h7l-1 8 9-12h-7z" />
                            </svg>
                            {{ action.label }}
                          </span>
                        }
                        @if (turn.state() === "thinking") {
                          <span class="assistant-dots" aria-label="Thinking">
                            <i></i><i></i><i></i>
                          </span>
                        } @else {
                          <div
                            class="assistant-md"
                            [innerHTML]="render(turn.answer())"
                          ></div>
                        }
                        @if (turn.uncovered() && turn.state() === "done") {
                          <div class="assistant-gap" role="status">
                            @switch (turn.request()) {
                              @case ("sent") {
                                <p class="assistant-gap-title ok">
                                  Request sent
                                </p>
                                <p>
                                  The team has this in the writing queue. You'll
                                  get a notification when it publishes.
                                </p>
                              }
                              @default {
                                <p class="assistant-gap-title">
                                  Not covered yet
                                </p>
                                <p>
                                  The knowledge base doesn't have an article for
                                  this. Ask the team to write one?
                                </p>
                                @if (turn.request() === "failed") {
                                  <p class="assistant-gap-error">
                                    The request didn't go through. Try again.
                                  </p>
                                }
                                <button
                                  type="button"
                                  class="primary small"
                                  [disabled]="turn.request() === 'sending'"
                                  (click)="assistant.requestArticle(turn)"
                                >
                                  {{
                                    turn.request() === "sending"
                                      ? "Sending…"
                                      : "Request an article"
                                  }}
                                </button>
                              }
                            }
                          </div>
                        }
                        @if (turn.state() === "stopped") {
                          <span class="assistant-stopped" role="status">
                            <i aria-hidden="true"></i>
                            Stopped{{
                              turn.answer() ? " before finishing" : ""
                            }}
                          </span>
                        }
                        @if (turn.sources().length > 0) {
                          <div class="assistant-sources">
                            <span class="assistant-sources-label">Sources</span>
                            @for (source of turn.sources(); track source.slug) {
                              <a
                                class="assistant-source"
                                [routerLink]="['/articles', source.slug]"
                                (click)="close()"
                              >
                                {{ source.title }}
                                <svg
                                  aria-hidden="true"
                                  width="11"
                                  height="11"
                                  viewBox="0 0 24 24"
                                  fill="none"
                                  stroke="currentColor"
                                  stroke-width="2.6"
                                  stroke-linecap="round"
                                  stroke-linejoin="round"
                                >
                                  <path d="M9 6l6 6-6 6" />
                                </svg>
                              </a>
                            }
                          </div>
                        }
                      </div>
                    </div>
                  }
                </div>

                <form class="assistant-compose" (submit)="send($event)">
                  <input
                    #ask
                    [value]="draft()"
                    (input)="onDraft($event)"
                    (keydown.enter)="send($event)"
                    [placeholder]="
                      listening()
                        ? 'Listening…'
                        : 'Ask about the knowledge base…'
                    "
                    aria-label="Ask the assistant"
                    autocomplete="off"
                  />
                  @if (speechSupported) {
                    <button
                      type="button"
                      class="icon-btn assistant-mic"
                      [class.listening]="listening()"
                      [attr.aria-pressed]="listening()"
                      [attr.aria-label]="
                        listening() ? 'Stop listening' : 'Ask by voice'
                      "
                      [title]="listening() ? 'Stop listening' : 'Ask by voice'"
                      [disabled]="assistant.busy()"
                      (click)="toggleMic()"
                    >
                      <svg
                        aria-hidden="true"
                        width="18"
                        height="18"
                        viewBox="0 0 24 24"
                        fill="none"
                        stroke="currentColor"
                        stroke-width="2"
                        stroke-linecap="round"
                        stroke-linejoin="round"
                      >
                        <rect x="9" y="3" width="6" height="11" rx="3" />
                        <path d="M5 11a7 7 0 0 0 14 0" />
                        <path d="M12 18v3" />
                      </svg>
                    </button>
                  }
                  @if (assistant.busy()) {
                    <button
                      type="button"
                      class="secondary"
                      (click)="assistant.stop()"
                    >
                      Stop
                    </button>
                  } @else {
                    <button
                      type="submit"
                      class="primary"
                      [disabled]="!canSend()"
                    >
                      Send
                    </button>
                  }
                </form>
              }
            </section>
          }

          @switch (assistant.phase()) {
            @case ("offer") {
              <button
                type="button"
                class="assistant-offer glass2"
                [title]="offerHint()"
                (click)="assistant.enable()"
              >
                <span class="assistant-spark" aria-hidden="true"></span>
                Load AI Assistant
              </button>
            }
            @case ("loading") {
              <span
                class="assistant-offer glass2 is-loading"
                role="progressbar"
                [attr.aria-valuenow]="percent() || null"
                aria-valuemin="0"
                aria-valuemax="100"
                [attr.aria-label]="loadingLabel()"
              >
                <span
                  class="assistant-fill"
                  [class.indeterminate]="percent() === 0"
                  [style.width.%]="percent() || 100"
                  aria-hidden="true"
                ></span>
                <span class="assistant-fill-label">{{ loadingLabel() }}</span>
              </span>
            }
            @case ("error") {
              <button
                type="button"
                class="assistant-offer glass2 is-error"
                (click)="assistant.enable()"
                [title]="assistant.error() ?? ''"
              >
                Assistant failed. Retry
              </button>
            }
            @case ("ready") {
              <div class="assistant-launch">
                <span class="assistant-hint glass2" aria-hidden="true">
                  Assistant <kbd kbKey="slash">/</kbd>
                </span>
                <button
                  type="button"
                  class="assistant-bubble"
                  [class.open]="panel.active()"
                  [class.thinking]="assistant.busy() && !panel.active()"
                  [class.popping]="popping()"
                  [class.quiet]="quiet()"
                  (animationend)="onBubbleAnimationEnd($event)"
                  [attr.aria-expanded]="panel.active()"
                  [attr.aria-label]="
                    unread() > 0
                      ? 'Knowledge base assistant, ' + unread() + ' unread'
                      : 'Knowledge base assistant'
                  "
                  (click)="toggle()"
                >
                  @if (unread() > 0) {
                    <span class="assistant-unread" aria-hidden="true">
                      {{ unread() }}
                    </span>
                  }
                  <svg
                    aria-hidden="true"
                    width="22"
                    height="22"
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    stroke-width="2"
                    stroke-linejoin="round"
                    stroke-linecap="round"
                  >
                    <path
                      class="bubble-shell"
                      d="M21 12a8 8 0 0 1-11.6 7.1L4 20.5l1.4-5.2A8 8 0 1 1 21 12z"
                    />
                    <g class="bubble-dots" fill="currentColor" stroke="none">
                      <circle class="bubble-dot" cx="9" cy="12" r="1.4" />
                      <circle class="bubble-dot" cx="13" cy="12" r="1.4" />
                      <circle class="bubble-dot" cx="17" cy="12" r="1.4" />
                    </g>
                  </svg>
                </button>
              </div>
            }
          }
        </div>
      }
    }
  `,
})
export class AssistantWidgetComponent {
  /**
   * The store, its retrieval index, and the model adapters are the bulk of
   * the assistant's code and none of it is needed to paint the page. The
   * chunk is fetched when the browser goes idle and the store is created
   * then; the dock renders once it exists.
   */
  private readonly loadStore = injectAsync(() =>
    import("./assistant-store.service").then((m) => m.AssistantStore),
  );
  readonly store = signal<AssistantStore | null>(null);
  private readonly articles = inject(ArticlesStore);
  /** The dock, bubble included: pointer events here never close the panel. */
  readonly hostElement =
    inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  readonly panel = new Presence(160);
  readonly draft = signal("");

  private readonly log = viewChild<ElementRef<HTMLElement>>("log");
  private readonly ask = viewChild<ElementRef<HTMLInputElement>>("ask");

  /** True while the mic is turning speech into text. */
  readonly listening = signal(false);

  /** Nothing goes out while the mic is still turning speech into text. */
  readonly canSend = computed(
    () =>
      this.draft().trim().length > 0 &&
      !this.store()?.busy() &&
      !this.listening(),
  );

  readonly percent = computed(() =>
    Math.round((this.store()?.progress() ?? 0) * 100),
  );

  /**
   * What the click costs. The browser's own model is already on the machine;
   * ours is a real download, and saying so beats a surprise progress bar.
   */
  readonly offerHint = computed(() =>
    this.store()?.engine() === "webllm"
      ? "Downloads a language model to this browser, about 800MB, once."
      : "Uses the language model built into your browser.",
  );

  /**
   * Starter questions: what this user asked before, when those answers
   * still have live articles behind them, topped up from the most recent
   * published articles. Both inputs are signals, so an unpublished article
   * removes its suggestion immediately.
   */
  readonly suggestions = computed(() => {
    const fromArticles = this.articles
      .articles()
      .slice(0, 3)
      .map((article) => `How do I ${lowerFirst(article.title)}?`);
    const seen = new Set<string>();
    return [...(this.store()?.recentQuestions() ?? []), ...fromArticles]
      .filter((question) => {
        const key = question.toLowerCase();
        if (seen.has(key)) {
          return false;
        }
        seen.add(key);
        return true;
      })
      .slice(0, 3);
  });

  private lastMarkdown = "";
  private lastHtml = "";

  readonly loadingLabel = computed(() => {
    const percent = this.percent();
    return percent > 0 && percent < 100
      ? `Downloading model… ${percent}%`
      : "Starting assistant…";
  });

  /** Answers that finished while the panel was closed. */
  readonly unread = signal(0);
  private seenFinished = 0;
  private readonly finished = computed(
    () =>
      (this.store()?.turns() ?? []).filter(
        (turn) => !["thinking", "streaming"].includes(turn.state()),
      ).length,
  );

  constructor() {
    void onIdle()
      .then(() => this.loadStore())
      .then((store) => this.store.set(store));
    effect(() => {
      // An answer completing while the panel is closed counts as unread;
      // opening the panel, or starting over, clears the count.
      const finished = this.finished();
      const open = this.panel.active();
      untracked(() => {
        if (open || finished < this.seenFinished) {
          this.seenFinished = finished;
          this.unread.set(0);
        } else {
          this.unread.set(finished - this.seenFinished);
        }
      });
    });
    effect(() => {
      // Track the streaming answer as well as the turn count so the log
      // follows the text as it arrives, not just when a turn is added.
      const turns = this.store()?.turns() ?? [];
      turns[turns.length - 1]?.answer();
      const element = this.log()?.nativeElement;
      if (element) {
        queueMicrotask(() => {
          element.scrollTop = element.scrollHeight;
        });
      }
    });
  }

  /** One-shot bubble animation when the chat is opened. */
  readonly popping = signal(false);
  /** Closing pops without the typing dots. */
  readonly quiet = signal(false);
  private readonly shortcuts = inject(Shortcuts);
  private readonly dock = inject(AssistantDock);
  /** A tool (see agent/shell-tools) asked for the panel: open it, once. */
  private readonly openOnRequest = effect(() => {
    if (this.dock.openRequests() > 0) {
      untracked(() => {
        if (!this.panel.active()) {
          this.quiet.set(false);
          this.popping.set(true);
          this.panel.show();
        }
      });
    }
  });

  onBubbleAnimationEnd(event: AnimationEvent): void {
    if (event.animationName === "kb-bubble-wiggle") {
      this.popping.set(false);
    }
  }

  toggle(): void {
    if (this.panel.active()) {
      // A quieter wag on the way out: no typing dots.
      this.quiet.set(true);
      this.popping.set(true);
      this.close();
      return;
    }
    this.quiet.set(false);
    this.popping.set(true);
    this.panel.show();
  }

  close(): void {
    this.panel.hide();
  }

  /**
   * Answers arrive as light Markdown; render them with the same escape-first
   * pass articles use. Memoised on the text so streaming re-renders stay cheap.
   */
  render(markdown: string): string {
    if (markdown !== this.lastMarkdown) {
      this.lastMarkdown = markdown;
      this.lastHtml = renderSafe(normalizeSteps(markdown));
    }
    return this.lastHtml;
  }

  readonly view = signal<"chat" | "history">("chat");
  readonly relativeWhen = relativeWhen;

  toggleHistory(): void {
    this.view.update((view) => (view === "history" ? "chat" : "history"));
  }

  openChat(id: string): void {
    void this.store()?.open(id);
    this.view.set("chat");
  }

  newChat(): void {
    void this.store()?.reset();
    this.view.set("chat");
    this.ask()?.nativeElement.focus();
  }

  askSuggestion(question: string): void {
    this.draft.set("");
    void this.store()?.ask(question);
  }

  /** Speech-to-text through the browser's own recognizer, where it has one. */
  readonly speechSupported = speechRecognizer() !== null;
  private recognizer: SpeechRecognitionLike | null = null;

  toggleMic(): void {
    if (this.listening()) {
      this.recognizer?.stop();
      return;
    }
    const Recognizer = speechRecognizer();
    if (!Recognizer) {
      return;
    }
    const base = this.draft().trim();
    const recognizer = new Recognizer();
    recognizer.lang = navigator.language || "en-US";
    recognizer.interimResults = true;
    recognizer.continuous = false;
    recognizer.onresult = (event) => {
      if (this.recognizer !== recognizer) {
        return;
      }
      let heard = "";
      for (let i = event.resultIndex; i < event.results.length; i++) {
        heard += event.results[i]?.[0]?.transcript ?? "";
      }
      this.draft.set(base ? `${base} ${heard.trim()}` : heard.trim());
    };
    recognizer.onend = () => {
      if (this.recognizer !== recognizer) {
        return;
      }
      this.recognizer = null;
      this.draft.update((text) => tidyTranscript(text));
      this.listening.set(false);
      this.ask()?.nativeElement.focus();
    };
    recognizer.onerror = () => {
      if (this.recognizer !== recognizer) {
        return;
      }
      this.recognizer = null;
      this.listening.set(false);
    };
    this.recognizer = recognizer;
    this.listening.set(true);
    recognizer.start();
  }

  onDraft(event: Event): void {
    this.draft.set((event.target as HTMLInputElement).value);
  }

  /**
   * Enter is handled on the field as well as the form: preventing the key's
   * default stops the implicit submit, so the question is sent exactly once
   * whichever path the browser takes.
   */
  send(event: Event): void {
    event.preventDefault();
    if (this.listening()) {
      // Enter while dictating finishes the transcript; it is sent only once
      // the tidied text is in the field and the user confirms it.
      this.recognizer?.stop();
      return;
    }
    if (!this.canSend()) {
      return;
    }
    const question = this.draft();
    this.draft.set("");
    void this.store()?.ask(question);
  }

  /**
   * A press anywhere outside the dock closes the panel, like the menus.
   * Checked on pointerdown against the event's dispatch path rather than on
   * click against the target: buttons inside the panel often leave the DOM
   * as a result of the click (Send becomes Stop, New chat disappears, a
   * history row switches view), and a detached target no longer counts as
   * inside the host.
   */
  /**
   * "/" toggles the assistant from anywhere the user is not typing. In the
   * assistant's own field it also closes the panel while the field is
   * empty, so open and close are the same key; once a question is being
   * typed a slash is just a slash.
   */
  onDocumentKeydown(event: KeyboardEvent): void {
    if (
      event.repeat ||
      event.key !== "/" ||
      event.metaKey ||
      event.ctrlKey ||
      event.altKey ||
      this.store()?.phase() !== "ready"
    ) {
      return;
    }
    const inOwnField = event.target === this.ask()?.nativeElement;
    if (isEditable(event.target) && !(inOwnField && !this.draft().trim())) {
      return;
    }
    event.preventDefault();
    if (inOwnField) {
      // The document listener ignores keys typed into fields; this one is
      // the shortcut, so the hints should flash for it too.
      this.shortcuts.announce("slash");
    }
    this.toggle();
  }
}

function lowerFirst(text: string): string {
  return text.charAt(0).toLowerCase() + text.slice(1);
}

/** The subset of the Web Speech API the mic button uses. */
interface SpeechRecognitionLike {
  lang: string;
  interimResults: boolean;
  continuous: boolean;
  onresult: ((event: SpeechResultEventLike) => void) | null;
  onend: (() => void) | null;
  onerror: (() => void) | null;
  start(): void;
  stop(): void;
}

interface SpeechResultEventLike {
  resultIndex: number;
  results: ArrayLike<ArrayLike<{ transcript: string }>>;
}

function speechRecognizer(): (new () => SpeechRecognitionLike) | null {
  if (typeof window === "undefined") {
    return null;
  }
  const host = window as unknown as Record<string, unknown>;
  const ctor = host["SpeechRecognition"] ?? host["webkitSpeechRecognition"];
  return typeof ctor === "function"
    ? (ctor as new () => SpeechRecognitionLike)
    : null;
}
