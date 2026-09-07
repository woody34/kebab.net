import { inject } from "@angular/core";
import { CanActivateFn, Router, UrlTree } from "@angular/router";
import { SessionStore } from "../session.service";

/** Route to the 403 page, recording which role the page needs. */
function forbidden(router: Router, need: string, from: string): UrlTree {
  return router.createUrlTree(["/forbidden"], {
    queryParams: { need, from },
  });
}

/**
 * A signed-in session, optionally holding a role. Guests go to the login
 * page with a return path; the wrong role goes to the 403 page.
 */
function requireSession(role?: {
  allowed: (session: SessionStore) => boolean;
  need: string;
}): CanActivateFn {
  return async (_route, state) => {
    const session = inject(SessionStore);
    const router = inject(Router);
    await session.ensure();
    if (!session.identity()) {
      return router.createUrlTree(["/login"], {
        queryParams: { next: state.url },
      });
    }
    if (role && !role.allowed(session)) {
      return forbidden(router, role.need, state.url);
    }
    return true;
  };
}

export const authGuard = requireSession();

export const reviewerGuard = requireSession({
  allowed: (session) => session.mayReview(),
  need: "reviewers",
});

export const adminGuard = requireSession({
  allowed: (session) => session.mayAdmin(),
  need: "admins",
});

export const controlGuard = requireSession({
  allowed: (session) => session.mayControl(),
  need: "root",
});

export const guestGuard: CanActivateFn = async () => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  // A sign-out keeps the identity until the login page has landed.
  if (session.signingOut()) {
    return true;
  }
  return session.identity() ? router.createUrlTree(["/"]) : true;
};
