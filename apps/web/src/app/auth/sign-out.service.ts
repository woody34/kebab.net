import { Service, inject } from "@angular/core";
import { Router } from "@angular/router";
import { SessionStore } from "../session.service";

/** How long the chrome fades before the page transition starts. */
const FADE_MS = 180;

/**
 * Sign out without a flash. Clearing the identity first would re-render the
 * current page as signed out (skeletons, empty states) for a frame before
 * the login page arrives. Instead the chrome fades, the router moves to the
 * login page with its normal transition, and only then is the session
 * cleared, at which point the already-invisible chrome is removed.
 */
@Service()
export class SignOutFlow {
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);

  async run(): Promise<void> {
    if (this.session.signingOut()) {
      return;
    }
    this.session.signingOut.set(true);
    try {
      await new Promise((resolve) => setTimeout(resolve, FADE_MS));
      await this.router.navigateByUrl("/login");
      await this.session.signOut();
    } finally {
      this.session.signingOut.set(false);
    }
  }
}
