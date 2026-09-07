import "zone.js";
import { bootstrapApplication } from "@angular/platform-browser";
import {
  provideHttpClient,
  withInterceptors,
  withXhr,
} from "@angular/common/http";
import { inject, provideZoneChangeDetection } from "@angular/core";
import {
  provideRouter,
  Routes,
  TitleStrategy,
  withComponentInputBinding,
  withInMemoryScrolling,
  withViewTransitions,
} from "@angular/router";
import { AppComponent } from "./app/app.component";
import { ViewTransitions } from "./app/shared/view-transitions.service";
import { HeldViewportScroller } from "./app/shared/scroll-hold";
import { ViewportScroller } from "@angular/common";
import { KebabTitleStrategy } from "./app/shared/title-strategy.service";
import { authInterceptor } from "./app/api.service";
import {
  adminGuard,
  authGuard,
  controlGuard,
  guestGuard,
  reviewerGuard,
} from "./app/auth/auth.guards";

const routes: Routes = [
  {
    path: "login",
    title: "Sign in",
    data: { description: "Sign in to read verified product documentation." },
    canActivate: [guestGuard],
    loadComponent: () =>
      import("./app/auth/login.page").then((module) => module.LoginPage),
  },
  {
    path: "",
    title: "Knowledge Base",
    data: {
      description:
        "Browse and search verified, reviewed product documentation by category.",
    },
    canActivate: [authGuard],
    loadComponent: () =>
      import("./app/reader/knowledge-base.page").then(
        (module) => module.KnowledgeBasePage,
      ),
  },
  {
    path: "articles/:slug",
    canActivate: [authGuard],
    title: "Article",
    // Replaced with the article's own overview once it loads.
    data: { description: "A verified, step-by-step product guide." },
    loadComponent: () =>
      import("./app/reader/article.page").then((module) => module.ArticlePage),
  },
  {
    path: "reviews",
    title: "Review queue",
    data: {
      description: "Drafts waiting on review, publication, or re-verification.",
    },
    canActivate: [reviewerGuard],
    loadComponent: () =>
      import("./app/review/review-queue.page").then(
        (module) => module.ReviewQueuePage,
      ),
  },
  {
    path: "reviews/:articleId",
    canActivate: [reviewerGuard],
    title: "Review",
    data: {
      description: "Compare a proposed revision against what is published.",
    },
    loadComponent: () =>
      import("./app/review/review-detail.page").then(
        (module) => module.ReviewDetailPage,
      ),
  },
  {
    path: "settings",
    title: "Settings",
    data: {
      description: "Your profile, bookmarks, subscriptions, and notifications.",
    },
    canActivate: [authGuard],
    loadComponent: () =>
      import("./app/account/settings.page").then(
        (module) => module.SettingsPage,
      ),
  },
  {
    path: "control",
    title: "Control",
    data: { description: "Tenant branding, appearance, and site-wide copy." },
    canActivate: [controlGuard],
    loadComponent: () =>
      import("./app/account/control.page").then((module) => module.ControlPage),
  },
  {
    path: "feedback",
    title: "Feedback",
    data: {
      description: "Reader feedback and article requests awaiting triage.",
    },
    canActivate: [adminGuard],
    loadComponent: () =>
      import("./app/account/feedback.page").then(
        (module) => module.FeedbackPage,
      ),
  },
  { path: "account", redirectTo: "settings" },
  {
    path: "forbidden",
    canActivate: [authGuard],
    data: {
      kind: "forbidden",
      description: "You do not have access to this page.",
    },
    loadComponent: () =>
      import("./app/errors/error.page").then((module) => module.ErrorPage),
  },
  {
    path: "not-found",
    canActivate: [authGuard],
    data: { kind: "not-found", description: "This page could not be found." },
    loadComponent: () =>
      import("./app/errors/error.page").then((module) => module.ErrorPage),
  },
  {
    // Unknown addresses keep their URL so the 404 can show it.
    path: "**",
    canActivate: [authGuard],
    data: { kind: "not-found", description: "This page could not be found." },
    loadComponent: () =>
      import("./app/errors/error.page").then((module) => module.ErrorPage),
  },
];

bootstrapApplication(AppComponent, {
  providers: [
    provideZoneChangeDetection(),
    { provide: TitleStrategy, useClass: KebabTitleStrategy },
    { provide: ViewportScroller, useClass: HeldViewportScroller },
    provideHttpClient(withXhr(), withInterceptors([authInterceptor])),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withInMemoryScrolling({
        scrollPositionRestoration: "enabled",
        anchorScrolling: "enabled",
      }),
      withViewTransitions({
        skipInitialTransition: true,
        onViewTransitionCreated: (info) =>
          inject(ViewTransitions).onCreated(info),
      }),
    ),
  ],
}).catch((error) => console.error(error));
