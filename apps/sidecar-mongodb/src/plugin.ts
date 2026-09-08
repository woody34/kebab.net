import { MongoServerError, type Db } from "mongodb";
import { subjects } from "./subjects.ts";

export type BusError = {
  code: string;
  message: string;
  slug?: string;
  aggregateId?: string;
  expected?: number;
  actual?: number;
};

export type BusRequest = { requestId: string; payload: unknown };
export type BusReply = {
  requestId: string;
  ok: boolean;
  body: unknown;
  error: BusError | null;
};

type ArticleDoc = {
  _id: string;
  slug: string;
  category: string;
  title: string;
  publishedRevisionId: string | null;
  revisions: Array<{ id: string; status: string } & Record<string, unknown>>;
  audit: unknown[];
};

const newestFirst = (left: string, right: string) => (left < right ? 1 : left > right ? -1 : 0);

const slugConflict = (slug: string): BusError => ({
  code: "slug_conflict",
  message: `An article with slug "${slug}" already exists`,
  slug,
});

const backend = (message: string): BusError => ({ code: "backend", message });

const ok = (requestId: string, body: unknown): BusReply => ({
  requestId,
  ok: true,
  body,
  error: null,
});

const fail = (requestId: string, error: BusError): BusReply => ({
  requestId,
  ok: false,
  body: null,
  error,
});

const isDuplicate = (error: unknown) => error instanceof MongoServerError && error.code === 11000;

const articleBody = (doc: ArticleDoc) => ({
  id: doc._id,
  slug: doc.slug,
  category: doc.category,
  title: doc.title,
  publishedRevisionId: doc.publishedRevisionId,
  revisions: doc.revisions,
  audit: doc.audit,
});

const fromArticlePayload = (payload: Record<string, unknown>): ArticleDoc => ({
  _id: String(payload.id),
  slug: String(payload.slug),
  category: String(payload.category),
  title: String(payload.title),
  publishedRevisionId: (payload.publishedRevisionId as string | null) ?? null,
  revisions: (payload.revisions as ArticleDoc["revisions"]) ?? [],
  audit: (payload.audit as unknown[]) ?? [],
});


type RevisionMove = { revisionId: string; status: string; version: string | null };

type ArticlePatchPayload = {
  id: string;
  publishedRevisionId: string | null;
  addedRevisions: ArticleDoc["revisions"];
  movedRevisions: RevisionMove[];
  addedAudit: unknown[];
};

/**
 * The update an article patch becomes. Appending to `revisions` and rewriting a
 * status inside `revisions` are two operators over one path, which Mongo
 * refuses as a conflict — and ingest does both at once, adding a revision while
 * superseding the previous head. So the whole patch is one aggregation-pipeline
 * stage instead: `$map` rewrites the statuses that moved, `$concatArrays`
 * appends, and the two land in a single atomic update. A pair of ordered writes
 * would be simpler to read but could half-apply, leaving an article carrying a
 * new revision with the old one never superseded.
 */
const articlePatchPipeline = (patch: ArticlePatchPayload) => {
  const moved = patch.movedRevisions ?? [];
  const added = patch.addedRevisions ?? [];
  const audit = patch.addedAudit ?? [];

  const rewritten = moved.length
    ? {
        $map: {
          input: "$revisions",
          as: "revision",
          in: {
            $mergeObjects: [
              "$$revision",
              {
                $switch: {
                  branches: moved.map((move) => ({
                    case: { $eq: ["$$revision.id", move.revisionId] },
                    then:
                      move.version === null || move.version === undefined
                        ? { status: move.status }
                        : { status: move.status, version: move.version },
                  })),
                  default: {},
                },
              },
            ],
          },
        },
      }
    : "$revisions";

  return [
    {
      $set: {
        publishedRevisionId: patch.publishedRevisionId ?? null,
        revisions: added.length ? { $concatArrays: [rewritten, added] } : rewritten,
        ...(audit.length ? { audit: { $concatArrays: ["$audit", audit] } } : {}),
      },
    },
  ];
};

type SessionDoc = {
  id: string;
  uid: string;
  roles: string[];
  issuedAt: string;
  expiresAt: string;
};

type StoredSession = {
  _id: string;
  uid: string;
  roles: string[];
  issuedAt: string;
  expiresAt: string;
  expiresAtInstant: Date;
};

const sessionReply = (row: StoredSession) => ({
  id: row._id,
  uid: row.uid,
  roles: row.roles,
  issuedAt: row.issuedAt,
  expiresAt: row.expiresAt,
});

type LoginAttemptDoc = {
  _id: string;
  failures: number;
  firstFailureAt: string;
  refusedUntil: string | null;
  expiresAt: Date;
};

const refusalStands = (row: LoginAttemptDoc, at: Date) =>
  !!row.refusedUntil && new Date(row.refusedUntil) > at;

/** The furthest refusal still standing across the subjects, or null. */
const soonestRefusal = (rows: LoginAttemptDoc[], now: string): string | null => {
  const at = new Date(now);
  const standing = rows
    .filter((row) => refusalStands(row, at))
    .map((row) => row.refusedUntil!)
    .sort();
  return standing.length ? standing[standing.length - 1]! : null;
};

async function newest<T extends { createdAt: string }>(
  db: Db,
  collection: string,
  filter: object,
): Promise<T | null> {
  const rows = await db
    .collection<T>(collection)
    .find(filter)
    .sort({ createdAt: -1 })
    .limit(1)
    .toArray();
  return rows[0] ?? null;
}

async function listNewest<T extends { createdAt?: string; printedAt?: string }>(
  db: Db,
  collection: string,
  filter: object,
  field: "createdAt" | "printedAt",
): Promise<T[]> {
  return db.collection<T>(collection).find(filter).sort({ [field]: -1 }).toArray();
}

/**
 * One index per query this file actually makes, in the order the query needs:
 * equality fields first, then the sort. A single-field index on the filter
 * leaves the sort to be done in memory, which Mongo will do until the result
 * set crosses 32 MB and then refuses outright — the failure arrives late, in
 * production, on the busiest tenant.
 *
 * Collections keyed only by _id (verifications, profiles, appearance) need
 * nothing added; _id is always indexed.
 */
export async function ensureIndexes(db: Db): Promise<void> {
  await Promise.all([
    // findBySlug, and the slug sort on both list queries below.
    db.collection("articles").createIndex({ slug: 1 }, { unique: true }),
    // findPublished: slug order over published articles only. Partial, because
    // the filter is "has one at all" — a plain compound index cannot answer
    // that without scanning the unpublished half.
    db.collection("articles").createIndex(
      { slug: 1 },
      {
        name: "published_slug",
        partialFilterExpression: { publishedRevisionId: { $type: "string" } },
      },
    ),
    // findByRevisionStatus: multikey over the revisions array, orders by slug.
    db.collection("articles").createIndex({ "revisions.status": 1, slug: 1 }),

    // findOpenByArticle, findByArticleId and listByArticle all take the
    // newest first for one article.
    db.collection("reviews").createIndex({ articleId: 1, createdAt: -1 }),

    db.collection("bookmarks").createIndex({ uid: 1, redactedAt: 1, createdAt: -1 }),
    db.collection("subscriptions").createIndex({ uid: 1, redactedAt: 1, createdAt: -1 }),
    db.collection("subscriptions").createIndex({ category: 1, redactedAt: 1, createdAt: -1 }),
    db.collection("inbox").createIndex({ recipientUid: 1, redactedAt: 1, createdAt: -1 }),

    // Triage lists are unfiltered and ordered by age, so the sort is the index.
    db.collection("feedback").createIndex({ createdAt: -1 }),
    db.collection("articleRequests").createIndex({ createdAt: -1 }),
    db.collection("articleRequests").createIndex({ articleId: 1, createdAt: -1 }),

    db.collection("helpfulness").createIndex({ slug: 1, createdAt: -1 }),
    db.collection("printAudits").createIndex({ articleId: 1, printedAt: -1 }),

    // Live sessions. Swept on expiry, and looked up by person so revoking
    // everything someone holds is one query rather than a scan.
    db.collection("sessions").createIndex(
      { expiresAtInstant: 1 },
      { name: "sessions_ttl", expireAfterSeconds: 0 },
    ),
    db.collection("sessions").createIndex({ uid: 1 }),

    // Sign-in counters sweep themselves. A refusal has to outlive the window
    // that earned it, so the TTL runs from expiresAt rather than from the
    // first failure, and Mongo deletes the row once it can no longer refuse.
    db.collection("loginAttempts").createIndex(
      { expiresAt: 1 },
      { name: "login_attempts_ttl", expireAfterSeconds: 0 },
    ),
  ]);
}

export async function handle(db: Db, subject: string, raw: Buffer | Uint8Array): Promise<Buffer> {
  const request = JSON.parse(Buffer.from(raw).toString("utf8")) as BusRequest;
  try {
    const reply = await dispatch(db, subject, request);
    return Buffer.from(JSON.stringify(reply), "utf8");
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    return Buffer.from(JSON.stringify(fail(request.requestId ?? "unknown", backend(message))), "utf8");
  }
}

async function dispatch(db: Db, subject: string, request: BusRequest): Promise<BusReply> {
  const payload = (request.payload ?? {}) as Record<string, unknown>;
  const id = request.requestId;

  switch (subject) {
    case subjects.articlesFindBySlug: {
      const doc = await db.collection<ArticleDoc>("articles").findOne({ slug: payload.slug });
      return ok(id, doc ? articleBody(doc) : null);
    }
    case subjects.articlesFindById: {
      const doc = await db.collection<ArticleDoc>("articles").findOne({ _id: String(payload.id) });
      return ok(id, doc ? articleBody(doc) : null);
    }
    case subjects.articlesCreate: {
      const doc = fromArticlePayload(payload);
      try {
        await db.collection<ArticleDoc>("articles").insertOne(doc);
        return ok(id, articleBody(doc));
      } catch (error) {
        if (isDuplicate(error)) {
          return fail(id, slugConflict(doc.slug));
        }
        throw error;
      }
    }
    case subjects.articlesSave: {
      const doc = fromArticlePayload(payload);
      try {
        await db.collection<ArticleDoc>("articles").replaceOne({ _id: doc._id }, doc, { upsert: true });
        return ok(id, articleBody(doc));
      } catch (error) {
        if (isDuplicate(error)) {
          return fail(id, slugConflict(doc.slug));
        }
        throw error;
      }
    }
    case subjects.articlesPatch: {
      const patch = payload as unknown as ArticlePatchPayload;
      const result = await db
        .collection<ArticleDoc>("articles")
        .updateOne({ _id: String(patch.id) }, articlePatchPipeline(patch));
      return result.matchedCount === 1
        ? ok(id, { applied: true })
        : fail(id, backend(`Cannot patch article "${patch.id}": no such article`));
    }
    case subjects.articlesFindPublished: {
      const docs = await db
        .collection<ArticleDoc>("articles")
        // $type rather than $ne: null. They select the same documents, since
        // the field is always present and either a string or null, but only
        // $type can be answered from an index.
        .find({ publishedRevisionId: { $type: "string" } })
        .sort({ slug: 1 })
        .toArray();
      const published = docs.filter((article) =>
        article.revisions.some(
          (revision) => revision.id === article.publishedRevisionId && revision.status === "published",
        ),
      );
      return ok(id, published.map(articleBody));
    }
    case subjects.articlesFindByRevisionStatus: {
      const status = String(payload.status);
      const docs = await db
        .collection<ArticleDoc>("articles")
        .find({ "revisions.status": status })
        .sort({ slug: 1 })
        .toArray();
      return ok(id, docs.map(articleBody));
    }
    case subjects.reviewsFindOpenByArticle: {
      const article = fromArticlePayload(payload);
      const reviews = await db
        .collection<{ articleId: string; headRevisionId: string; createdAt: string }>("reviews")
        .find({ articleId: article._id })
        .sort({ createdAt: -1 })
        .toArray();
      const open = reviews.find((review) => {
        const head = article.revisions.find((revision) => revision.id === review.headRevisionId);
        return head?.status === "inReview" || head?.status === "approved";
      });
      return ok(id, open ?? null);
    }
    case subjects.reviewsFindByArticleId: {
      const review = await newest(db, "reviews", { articleId: payload.articleId });
      return ok(id, review);
    }
    case subjects.reviewsSave: {
      const review = { ...payload, _id: String(payload.id) };
      await db.collection("reviews").replaceOne({ _id: review._id }, review, { upsert: true });
      return ok(id, payload);
    }
    case subjects.reviewsPatch: {
      // Nothing here shares a path, so plain operators do: head and assignees
      // are replaced, commits and verdicts appended.
      const commits = (payload.addedCommitRevisionIds as string[]) ?? [];
      const verdicts = (payload.addedVerdicts as unknown[]) ?? [];
      const assignees = payload.assignees as string[] | null | undefined;
      const update: Record<string, unknown> = {
        $set: {
          headRevisionId: payload.headRevisionId,
          ...(assignees ? { assignees } : {}),
        },
      };
      if (commits.length || verdicts.length) {
        update.$push = {
          ...(commits.length ? { commitRevisionIds: { $each: commits } } : {}),
          ...(verdicts.length ? { verdicts: { $each: verdicts } } : {}),
        };
      }
      const result = await db
        .collection<{ _id: string }>("reviews")
        .updateOne({ _id: String(payload.id) }, update);
      return result.matchedCount === 1
        ? ok(id, { applied: true })
        : fail(id, backend(`Cannot patch review "${payload.id}": no such review`));
    }
    case subjects.reviewsListByArticle: {
      const reviews = await listNewest(db, "reviews", { articleId: payload.articleId }, "createdAt");
      return ok(id, reviews);
    }
    case subjects.verificationsRecord: {
      await db
        .collection("verifications")
        .replaceOne({ _id: String(payload.slug) }, { ...payload, _id: String(payload.slug) }, { upsert: true });
      return ok(id, payload);
    }
    case subjects.verificationsFindBySlug: {
      const entry = await db.collection("verifications").findOne({ _id: String(payload.slug) });
      return ok(id, entry);
    }
    case subjects.verificationsFindBySlugs: {
      const slugs = (payload.slugs as string[]) ?? [];
      const rows = await db.collection("verifications").find({ _id: { $in: slugs } }).toArray();
      const map: Record<string, unknown> = {};
      for (const row of rows) {
        map[String(row._id)] = row;
      }
      return ok(id, map);
    }
    case subjects.bookmarksSave:
    case subjects.subscriptionsSave:
    case subjects.feedbackSave:
    case subjects.articleRequestsSave:
    case subjects.inboxSave: {
      const collection = collectionFor(subject);
      await db.collection(collection).replaceOne({ _id: String(payload.id) }, { ...payload, _id: String(payload.id) }, {
        upsert: true,
      });
      return ok(id, payload);
    }
    case subjects.bookmarksFind: {
      const row = await db
        .collection("bookmarks")
        .findOne({ _id: `${payload.uid}:${payload.slug}` });
      return ok(id, row);
    }
    case subjects.bookmarksListSaved: {
      const rows = await listNewest(
        db,
        "bookmarks",
        { uid: payload.uid, redactedAt: null },
        "createdAt",
      );
      return ok(id, rows);
    }
    case subjects.subscriptionsFind: {
      const row = await db
        .collection("subscriptions")
        .findOne({ _id: `${payload.uid}:${payload.category}` });
      return ok(id, row);
    }
    case subjects.subscriptionsListFollowed: {
      const rows = await listNewest(
        db,
        "subscriptions",
        { uid: payload.uid, redactedAt: null },
        "createdAt",
      );
      return ok(id, rows);
    }
    case subjects.subscriptionsListFollowers: {
      const rows = await listNewest(
        db,
        "subscriptions",
        { category: payload.category, redactedAt: null },
        "createdAt",
      );
      return ok(id, rows);
    }
    case subjects.feedbackFindById:
    case subjects.articleRequestsFindById:
    case subjects.inboxFindById: {
      const collection = collectionFor(subject);
      const row = await db.collection(collection).findOne({ _id: String(payload.id) });
      return ok(id, row);
    }
    case subjects.feedbackListForTriage: {
      return ok(id, await listNewest(db, "feedback", {}, "createdAt"));
    }
    case subjects.articleRequestsListForTriage: {
      return ok(id, await listNewest(db, "articleRequests", {}, "createdAt"));
    }
    case subjects.articleRequestsListForArticle: {
      return ok(
        id,
        await listNewest(db, "articleRequests", { articleId: payload.articleId }, "createdAt"),
      );
    }
    case subjects.inboxListInbox: {
      return ok(
        id,
        await listNewest(
          db,
          "inbox",
          { recipientUid: payload.uid, redactedAt: null },
          "createdAt",
        ),
      );
    }
    case subjects.inboxMarkAllRead: {
      // One write however full the inbox is, where the caller's fallback reads
      // every row and writes each unread one back on its own.
      const result = await db
        .collection("inbox")
        .updateMany(
          { recipientUid: payload.uid, redactedAt: null, readAt: null },
          { $set: { readAt: payload.at } },
        );
      return ok(id, result.modifiedCount);
    }
    case subjects.profilesSave: {
      await db
        .collection("profiles")
        .replaceOne({ _id: String(payload.uid) }, { ...payload, _id: String(payload.uid) }, { upsert: true });
      return ok(id, payload);
    }
    case subjects.profilesFindByUid: {
      const row = await db.collection("profiles").findOne({ _id: String(payload.uid) });
      if (!row || row.redactedAt) {
        return ok(id, null);
      }
      return ok(id, row);
    }
    case subjects.helpfulnessRecord: {
      await db.collection("helpfulness").insertOne({ ...payload, _id: String(payload.id) });
      return ok(id, payload);
    }
    case subjects.helpfulnessListForSlug: {
      const rows = await listNewest(db, "helpfulness", { slug: payload.slug }, "createdAt");
      return ok(id, rows);
    }
    case subjects.printsRecord: {
      await db.collection("printAudits").insertOne({ ...payload, _id: String(payload.id) });
      return ok(id, payload);
    }
    case subjects.printsListForArticle: {
      const rows = await listNewest(db, "printAudits", { articleId: payload.articleId }, "printedAt");
      return ok(id, rows);
    }
    case subjects.sessionsOpen: {
      const session = payload as unknown as SessionDoc;
      const doc = {
        _id: String(session.id),
        uid: String(session.uid),
        roles: session.roles ?? [],
        issuedAt: String(session.issuedAt),
        expiresAt: String(session.expiresAt),
        // A real date for the TTL; the string stays for the reply.
        expiresAtInstant: new Date(String(session.expiresAt)),
      };
      await db
        .collection<StoredSession>("sessions")
        .replaceOne({ _id: doc._id }, doc, { upsert: true });
      return ok(id, sessionReply(doc));
    }
    case subjects.sessionsFind: {
      const row = await db
        .collection<StoredSession>("sessions")
        .findOne({ _id: String(payload.id) });
      if (!row) {
        return ok(id, null);
      }

      // Expiry is enforced on read as well as by the TTL, which sweeps on its
      // own schedule and can leave a row a minute past its time.
      if (new Date(row.expiresAt) <= new Date(String(payload.now))) {
        return ok(id, null);
      }

      return ok(id, sessionReply(row));
    }
    case subjects.sessionsRevoke: {
      const result = await db
        .collection<StoredSession>("sessions")
        .deleteOne({ _id: String(payload.id) });
      return ok(id, result.deletedCount);
    }
    case subjects.sessionsRevokeAll: {
      const result = await db
        .collection<StoredSession>("sessions")
        .deleteMany({ uid: String(payload.uid) });
      return ok(id, result.deletedCount);
    }
    case subjects.loginThrottleRefusedUntil: {
      const now = String(payload.now);
      const rows = await db
        .collection<LoginAttemptDoc>("loginAttempts")
        .find({ _id: { $in: (payload.subjects as string[]) ?? [] } })
        .toArray();
      return ok(id, { refusedUntil: soonestRefusal(rows, now) });
    }
    case subjects.loginThrottleFail: {
      const now = String(payload.now);
      const nowAt = new Date(now);
      const subjectList = (payload.subjects as string[]) ?? [];
      const windowMs = Number(payload.windowMs ?? 15 * 60_000);
      const refusalMs = Number(payload.refusalMs ?? 15 * 60_000);
      const maxFailures = Number(payload.maxFailures ?? 10);

      const rows: LoginAttemptDoc[] = [];
      for (const subject of subjectList) {
        // findOneAndUpdate rather than read-then-write: two instances failing
        // the same account at once must not each read 9 and each store 10.
        const bumped = await db
          .collection<LoginAttemptDoc>("loginAttempts")
          .findOneAndUpdate(
            { _id: subject },
            {
              $inc: { failures: 1 },
              $setOnInsert: { firstFailureAt: now },
            },
            { upsert: true, returnDocument: "after" },
          );
        if (!bumped) {
          continue;
        }

        // A window that has run out starts again from this failure, unless a
        // refusal is still standing, which would otherwise hand the budget
        // straight back to whoever earned it.
        const stale =
          !refusalStands(bumped, nowAt) &&
          new Date(bumped.firstFailureAt).getTime() + windowMs <= nowAt.getTime();
        const failures = stale ? 1 : bumped.failures;
        // A refusal already standing is left where it is rather than pushed
        // out by every further attempt. Sliding it would let an attacker keep
        // the account's owner locked out indefinitely, and it buys nothing:
        // the attempts are being refused either way.
        const refusedUntil = refusalStands(bumped, nowAt)
          ? bumped.refusedUntil
          : failures >= maxFailures
            ? new Date(nowAt.getTime() + refusalMs).toISOString()
            : null;
        const settled: LoginAttemptDoc = {
          _id: subject,
          failures,
          firstFailureAt: stale ? now : bumped.firstFailureAt,
          refusedUntil: refusedUntil ?? null,
          // What the TTL sweeps on: the later of the window and any refusal.
          expiresAt: new Date(
            Math.max(
              new Date(stale ? now : bumped.firstFailureAt).getTime() + windowMs,
              refusedUntil ? new Date(refusedUntil).getTime() : 0,
            ),
          ),
        };
        await db.collection<LoginAttemptDoc>("loginAttempts").replaceOne({ _id: subject }, settled);
        rows.push(settled);
      }

      return ok(id, { refusedUntil: soonestRefusal(rows, now) });
    }
    case subjects.loginThrottleSucceed: {
      const result = await db
        .collection<LoginAttemptDoc>("loginAttempts")
        .deleteMany({ _id: { $in: (payload.subjects as string[]) ?? [] } });
      return ok(id, result.deletedCount);
    }
    case subjects.appearanceLoad: {
      const row = await db.collection<{ json?: string }>("appearance").findOne({ _id: "site" });
      return ok(id, { json: row?.json ?? "{}" });
    }
    case subjects.appearanceSave: {
      const json = String(payload.json ?? "{}");
      await db.collection("appearance").replaceOne({ _id: "site" }, { _id: "site", json }, { upsert: true });
      return ok(id, { json });
    }
    default:
      return fail(id, backend(`Unknown subject ${subject}`));
  }
}

function collectionFor(subject: string): string {
  if (subject.startsWith("kebab.data.bookmarks.")) {
    return "bookmarks";
  }
  if (subject.startsWith("kebab.data.subscriptions.")) {
    return "subscriptions";
  }
  if (subject.startsWith("kebab.data.feedback.")) {
    return "feedback";
  }
  if (subject.startsWith("kebab.data.articleRequests.")) {
    return "articleRequests";
  }
  if (subject.startsWith("kebab.data.inbox.")) {
    return "inbox";
  }
  throw new Error(`No collection for ${subject}`);
}

