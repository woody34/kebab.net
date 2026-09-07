import assert from "node:assert/strict";
import { test } from "node:test";
import { changedFields } from "./changed-fields.ts";

test("only the fields that moved are in the patch", () => {
  const stored = { title: "Lead", bio: "Reviews guides.", consent: true };
  assert.deepEqual(changedFields(stored, { ...stored, title: "Director" }), {
    title: "Director",
  });
  assert.deepEqual(changedFields(stored, stored), {});
});

test("a cleared field is carried as null, not dropped", () => {
  const stored = { title: "Lead", bio: "Reviews guides." };
  assert.deepEqual(changedFields(stored, { title: "Lead", bio: null }), {
    bio: null,
  });
});

test("absent and null are the same stored value, so neither is a change", () => {
  // The overlay leaves a key out to mean "no override"; the form builds the
  // same thing as an explicit null. Treating those as different would write
  // an override on every save of an untouched field.
  assert.deepEqual(
    changedFields({ showSaved: undefined }, { showSaved: null }),
    {},
  );
  assert.deepEqual(changedFields({}, { showSaved: null }), {});
  assert.deepEqual(changedFields({}, { showSaved: false }), {
    showSaved: false,
  });
});

test("with nothing stored yet, everything the form owns is the patch", () => {
  assert.deepEqual(changedFields(null, { title: "Lead" }), { title: "Lead" });
});

test("keys the form does not carry are left to whoever owns them", () => {
  // The logo key lives on the record but no form field writes it, so a patch
  // from this form must not speak for it.
  const patch = changedFields(
    { title: "Lead", logoKey: "branding/logo.png" },
    { title: "Chief" },
  );
  assert.deepEqual(patch, { title: "Chief" });
});
