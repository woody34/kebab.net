import "zone.js";
import { bootstrapApplication } from "@angular/platform-browser";
import { provideHttpClient, withInterceptors } from "@angular/common/http";
import {
  provideRouter,
  Routes,
  withComponentInputBinding,
} from "@angular/router";
import { AppComponent } from "./app/app.component";
import { authInterceptor } from "./app/api";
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
    canActivate: [guestGuard],
    loadComponent: () =>
      import("./app/auth/login.page").then((module) => module.LoginPage),
  },
  {
    path: "",
    canActivate: [authGuard],
    loadComponent: () =>
      import("./app/reader/knowledge-base.page").then(
        (module) => module.KnowledgeBasePage,
      ),
  },
  {
    path: "articles/:slug",
    canActivate: [authGuard],
    loadComponent: () =>
      import("./app/reader/article.page").then((module) => module.ArticlePage),
  },
  {
    path: "reviews",
    canActivate: [reviewerGuard],
    loadComponent: () =>
      import("./app/review/review-queue.page").then(
        (module) => module.ReviewQueuePage,
      ),
  },
  {
    path: "reviews/:articleId",
    canActivate: [reviewerGuard],
    loadComponent: () =>
      import("./app/review/review-detail.page").then(
        (module) => module.ReviewDetailPage,
      ),
  },
  {
    path: "settings",
    canActivate: [authGuard],
    loadComponent: () =>
      import("./app/account/settings.page").then(
        (module) => module.SettingsPage,
      ),
  },
  {
    path: "control",
    canActivate: [controlGuard],
    loadComponent: () =>
      import("./app/account/control.page").then(
        (module) => module.ControlPage,
      ),
  },
  {
    path: "feedback",
    canActivate: [adminGuard],
    loadComponent: () =>
      import("./app/account/feedback.page").then(
        (module) => module.FeedbackPage,
      ),
  },
  { path: "account", redirectTo: "settings" },
  { path: "**", redirectTo: "" },
];

bootstrapApplication(AppComponent, {
  providers: [
    provideHttpClient(withInterceptors([authInterceptor])),
    provideRouter(routes, withComponentInputBinding()),
  ],
}).catch((error) => console.error(error));
