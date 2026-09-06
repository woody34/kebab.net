import {
  HttpClient,
  HttpErrorResponse,
  HttpInterceptorFn,
} from "@angular/common/http";
import { Injectable, inject } from "@angular/core";
import { Observable, firstValueFrom } from "rxjs";
import { SessionStore } from "./session";
import { ToastStore } from "./shared/toast";

/** Normalized failure for any API call: HTTP errors and network failures alike. */
export class ApiError extends Error {
  constructor(
    readonly status: number | null,
    message: string,
    readonly cancelled = false,
  ) {
    super(message);
    this.name = "ApiError";
  }
}

export function describeError(error: unknown): string {
  return error instanceof ApiError
    ? error.message
    : "Something went wrong. Please try again.";
}

export function isCancelled(error: unknown): boolean {
  return error instanceof ApiError && error.cancelled;
}

/** Surface a mutation failure as a toast unless the caller aborted it. */
export function toastFailure(toasts: ToastStore, error: unknown): boolean {
  if (isCancelled(error)) {
    return true;
  }
  toasts.error(describeError(error));
  return false;
}

export type RequestOptions = {
  signal?: AbortSignal;
};

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const session = inject(SessionStore);
  const token = session.token();
  return next(
    request.clone({
      withCredentials: true,
      setHeaders: token ? { Authorization: `Bearer ${token}` } : {},
    }),
  );
};

@Injectable({ providedIn: "root" })
export class ApiService {
  private readonly http = inject(HttpClient);

  get<T>(url: string, options?: RequestOptions): Promise<T> {
    return this.send<T>("GET", url, undefined, options);
  }

  post<T = unknown>(
    url: string,
    body: unknown = {},
    options?: RequestOptions,
  ): Promise<T> {
    return this.send<T>("POST", url, body, options);
  }

  put<T = unknown>(
    url: string,
    body: unknown,
    options?: RequestOptions,
  ): Promise<T> {
    return this.send<T>("PUT", url, body, options);
  }

  delete<T = unknown>(url: string, options?: RequestOptions): Promise<T> {
    return this.send<T>("DELETE", url, undefined, options);
  }

  private async send<T>(
    method: string,
    url: string,
    body?: unknown,
    options?: RequestOptions,
  ): Promise<T> {
    try {
      return await firstValueFrom(
        bindAbort(
          this.http.request<T>(method, url, { body, withCredentials: true }),
          options?.signal,
        ),
      );
    } catch (error) {
      throw normalize(error, options?.signal);
    }
  }
}

function bindAbort<T>(
  source: Observable<T>,
  signal?: AbortSignal,
): Observable<T> {
  if (!signal) {
    return source;
  }
  return new Observable<T>((subscriber) => {
    if (signal.aborted) {
      subscriber.error(cancelledError());
      return;
    }
    const sub = source.subscribe(subscriber);
    const onAbort = () => {
      sub.unsubscribe();
      subscriber.error(cancelledError());
    };
    signal.addEventListener("abort", onAbort, { once: true });
    return () => {
      signal.removeEventListener("abort", onAbort);
      sub.unsubscribe();
    };
  });
}

function cancelledError(): ApiError {
  return new ApiError(null, "Request cancelled.", true);
}

function normalize(error: unknown, signal?: AbortSignal): ApiError {
  if (error instanceof ApiError) {
    return error;
  }
  if (signal?.aborted) {
    return cancelledError();
  }
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return new ApiError(
        null,
        "Network error. The server could not be reached.",
      );
    }
    return new ApiError(
      error.status,
      serverMessage(error.error) ?? `Request failed (HTTP ${error.status}).`,
    );
  }
  return new ApiError(null, "Something went wrong. Please try again.");
}

function serverMessage(body: unknown): string | null {
  if (typeof body !== "object" || body === null) {
    return null;
  }
  const message = (body as Record<string, unknown>)["error"];
  return typeof message === "string" && message ? message : null;
}
