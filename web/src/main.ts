import "zone.js";
import { bootstrapApplication } from "@angular/platform-browser";
import { provideHttpClient } from "@angular/common/http";
import { provideRouter, Routes } from "@angular/router";
import { AppComponent } from "./app/app.component";
import { KnowledgeBasePage } from "./app/reader/knowledge-base.page";
import { ArticlePage } from "./app/reader/article.page";
import { ReviewQueuePage } from "./app/review/review-queue.page";
import { ReviewDetailPage } from "./app/review/review-detail.page";
import { AccountPage } from "./app/account/account.page";

const routes: Routes = [
  { path: "", component: KnowledgeBasePage },
  { path: "articles/:slug", component: ArticlePage },
  { path: "reviews", component: ReviewQueuePage },
  { path: "reviews/:articleId", component: ReviewDetailPage },
  { path: "account", component: AccountPage },
  { path: "**", redirectTo: "" },
];

bootstrapApplication(AppComponent, {
  providers: [provideHttpClient(), provideRouter(routes)],
}).catch((error) => console.error(error));
