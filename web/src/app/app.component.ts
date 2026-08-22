import { Component, inject } from "@angular/core";
import { RouterLink, RouterOutlet } from "@angular/router";
import { SearchModalComponent } from "./search/search-modal.component";
import { SessionStore } from "./session";
import { TenantStore } from "./tenant";

@Component({
  selector: "kb-root",
  standalone: true,
  imports: [RouterOutlet, RouterLink, SearchModalComponent],
  template: `
    <nav class="shell-nav">
      <strong>{{ tenant.config()?.logoText ?? "Knowledge Base" }}</strong>
      <a routerLink="/">Knowledge base</a>
      @if (session.mayReview()) {
        <a routerLink="/reviews">Reviews</a>
      }
      <a routerLink="/account">Account</a>
    </nav>
    <router-outlet />
    <kb-search-modal />
  `,
})
export class AppComponent {
  readonly tenant = inject(TenantStore);
  readonly session = inject(SessionStore);
}
