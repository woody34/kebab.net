import {
  HttpClient,
  HttpErrorResponse,
  HttpInterceptorFn,
} from "@angular/common/http";
import { Injectable, inject } from "@angular/core";
import { firstValueFrom } from "rxjs";
import { SessionStore } from "./session";

/** Normalized failure for any API call: HTTP errors and network failures alike. */
export class ApiError extends Error {
  constructor(
    readonly status: number | null,
    message: string,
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

  get<T>(url: string): Promise<T> {
    return this.send<T>("GET", url);
  }

  post<T = unknown>(url: string, body: unknown = {}): Promise<T> {
    return this.send<T>("POST", url, body);
  }

  put<T = unknown>(url: string, body: unknown): Promise<T> {
    return this.send<T>("PUT", url, body);
  }

  delete<T = unknown>(url: string): Promise<T> {
    return this.send<T>("DELETE", url);
  }

  private async send<T>(
    method: string,
    url: string,
    body?: unknown,
  ): Promise<T> {
    try {
      return await firstValueFrom(
        this.http.request<T>(method, url, { body, withCredentials: true }),
      );
    } catch (error) {
      throw normalize(error);
    }
  }
}

function normalize(error: unknown): ApiError {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return new ApiError(null, "Network error — could not reach the server.");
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
