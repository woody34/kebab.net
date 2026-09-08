export function ok(requestId, body) {
  return { requestId, ok: true, body, error: null };
}

export function fail(requestId, code, message) {
  return { requestId, ok: false, body: null, error: { code, message } };
}

export function sessionBody(user) {
  return {
    uid: user.id,
    name: user.name ?? null,
    email: user.email ?? null,
    roles: [user.role ?? "Reader"],
  };
}

export async function userWithRole(auth, user) {
  if (!user?.email) {
    return user;
  }
  const ctx = await auth.$context;
  const found = await ctx.internalAdapter.findUserByEmail(user.email);
  const stored = found?.user ?? found;
  if (!stored || typeof stored !== "object") {
    return user;
  }
  return { ...user, ...stored };
}

export async function handleAuth(auth, subject, raw) {
  const request = JSON.parse(Buffer.from(raw).toString("utf8"));
  const id = request.requestId ?? "unknown";
  const payload = request.payload ?? {};
  try {
    switch (subject) {
      case "kebab.auth.signIn": {
        const result = await auth.api.signInEmail({
          body: {
            email: String(payload.email ?? "").trim(),
            password: String(payload.password ?? ""),
          },
        });
        const user = await userWithRole(auth, result?.user);
        if (!user?.id) {
          return fail(id, "invalid_token", "Invalid email or password");
        }
        return ok(id, sessionBody(user));
      }
      case "kebab.auth.account": {
        // What this person may do now, so a live session is checked against
        // the current record rather than the roles it was minted with.
        const uid = String(payload.uid ?? "");
        if (!uid) {
          return fail(id, "invalid_token", "No account id on the request");
        }
        const ctx = await auth.$context;
        const stored = await ctx.internalAdapter.findUserById(uid);
        const user = stored?.user ?? stored;
        return ok(id, user?.id ? sessionBody(user) : null);
      }
      case "kebab.auth.verify": {
        const token = String(payload.token ?? "");
        if (!token) {
          return fail(id, "missing_token", "No session token on the request");
        }
        const session = await auth.api.getSession({
          headers: { authorization: `Bearer ${token}` },
        });
        const user = await userWithRole(auth, session?.user);
        if (!user?.id) {
          return fail(id, "invalid_token", "Invalid session token");
        }
        return ok(id, sessionBody(user));
      }
      default:
        return fail(id, "backend", `Unknown subject ${subject}`);
    }
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    return fail(id, "invalid_token", message);
  }
}
