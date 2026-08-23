import { inject } from "@angular/core";
import { CanActivateFn, Router } from "@angular/router";
import { SessionStore } from "../session";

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

export const reviewerGuard: CanActivateFn = async () => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  if (!session.identity()) {
    return router.createUrlTree(["/login"]);
  }
  return session.mayReview() ? true : router.createUrlTree(["/"]);
};

export const adminGuard: CanActivateFn = async () => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  if (!session.identity()) {
    return router.createUrlTree(["/login"]);
  }
  return session.mayAdmin() ? true : router.createUrlTree(["/"]);
};

export const controlGuard: CanActivateFn = async () => {
  const session = inject(SessionStore);
  const router = inject(Router);
  await session.ensure();
  if (!session.identity()) {
    return router.createUrlTree(["/login"]);
  }
  return session.mayControl() ? true : router.createUrlTree(["/"]);
};

