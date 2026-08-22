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

const routes: Routes = [
  {
    path: "",
    loadComponent: () =>
      import("./app/reader/knowledge-base.page").then(
        (module) => module.KnowledgeBasePage,
      ),
  },
  {
    path: "articles/:slug",
    loadComponent: () =>
      import("./app/reader/article.page").then((module) => module.ArticlePage),
  },
  {
    path: "reviews",
    loadComponent: () =>
      import("./app/review/review-queue.page").then(
        (module) => module.ReviewQueuePage,
      ),
  },
  {
    path: "reviews/:articleId",
    loadComponent: () =>
      import("./app/review/review-detail.page").then(
        (module) => module.ReviewDetailPage,
      ),
  },
  {
    path: "account",
    loadComponent: () =>
      import("./app/account/account.page").then((module) => module.AccountPage),
  },
  { path: "**", redirectTo: "" },
];

bootstrapApplication(AppComponent, {
  providers: [
    provideHttpClient(withInterceptors([authInterceptor])),
    provideRouter(routes, withComponentInputBinding()),
  ],
}).catch((error) => console.error(error));
