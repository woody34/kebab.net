import { inject } from "@angular/core";
import { CanActivateFn, Router, UrlTree } from "@angular/router";
import { SessionStore } from "../session";

/** Route to the 403 page, recording which role the page needs. */
function forbidden(router: Router, need: string, from: string): UrlTree {
  return router.createUrlTree(["/forbidden"], {
    queryParams: { need, from },
  });
}

export const authGuard: CanActivateFn = async (_route, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  if (session.identity()) {
    return true;
  }
  return router.createUrlTree(["/login"], {
    queryParams: { next: state.url },
  });
};

export const guestGuard: CanActivateFn = async () => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  return session.identity() ? router.createUrlTree(["/"]) : true;
};

export const reviewerGuard: CanActivateFn = async (_route, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  if (!session.identity()) {
    return router.createUrlTree(["/login"], {
      queryParams: { next: state.url },
    });
  }
  return session.mayReview() ? true : forbidden(router, "reviewers", state.url);
};

export const adminGuard: CanActivateFn = async (_route, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  if (!session.identity()) {
    return router.createUrlTree(["/login"], {
      queryParams: { next: state.url },
    });
  }
  return session.mayAdmin() ? true : forbidden(router, "admins", state.url);
};

export const controlGuard: CanActivateFn = async (_route, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  if (!session.identity()) {
    return router.createUrlTree(["/login"], {
      queryParams: { next: state.url },
    });
  }
  return session.mayControl() ? true : forbidden(router, "root", state.url);
};
