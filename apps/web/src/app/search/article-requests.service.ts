import { Service, inject } from "@angular/core";
import { ApiService } from "../api.service";

export interface ArticleRequestBody {
  /** What the reader wants written up. */
  topic: string;
  /** The search or question that found nothing. */
  query: string;
  /** Anything more the reader added, or what the assistant answered. */
  context: string | null;
}

/**
 * The one write behind "Request this article": the search palette and the
 * assistant both land requests in the same admin triage queue.
 */
@Service()
export class ArticleRequests {
  private readonly api = inject(ApiService);

  submit(body: ArticleRequestBody): Promise<unknown> {
    return this.api.post("/api/kb/requests", body);
  }
}
