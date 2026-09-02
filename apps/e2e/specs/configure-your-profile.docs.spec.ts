import { accounts } from "../support/env.ts";
import { human } from "../support/humanize.ts";
import { signIn } from "../support/login.ts";
import { expect, test } from "../support/recorder.ts";

test("captures Configure your profile", async ({ page, docs }) => {
  const recorder = await docs.begin({
    title: "Configure your profile",
    audience: "Everyone with a kebab account",
    slug: "configure-your-profile",
    category: "Getting Started",
    tags: ["getting-started", "profile"],
    version: "1.0",
    lastReviewed: today(),
    overview:
      "Set the identity credited on articles you review, choose Light or Dark, and read your notifications.",
    prerequisites: [
      "A signed-in kebab account. Open Settings from the primary navigation.",
    ],
    complianceNote:
      "Do not enter PHI or patient information in your bio, title, or display name.",
    whatsNext:
      "After you consent to show your name and photo, readers see that byline on articles you approve. Reviewers continue with Complete a review.",
    relatedSlugs: ["access-the-knowledge-base", "complete-a-review"],
  });

  await signIn(page, accounts.reviewer);
  await page.goto("/settings");
  await expect(page.getByRole("heading", { name: "Settings" })).toBeVisible();
  await recorder.step({
    id: "settings",
    label: "Open Settings",
    screenshotFilename: "01-settings.png",
    caption:
      "Choose Settings in the primary navigation. The page has three cards: Profile (the identity on articles you review and approve), Appearance (theme for this device), and Notifications (the same inbox as the bell in the header).",
    narration:
      "Open Settings from the primary navigation. Profile, Appearance, and Notifications are the three cards.",
  });

  await expect(page.getByText("Display name")).toBeVisible();
  await recorder.step({
    id: "identity",
    label: "Set your reviewer identity",
    screenshotFilename: "02-identity.png",
    caption:
      "Fill in how you should appear when a reader opens an article you approved.\n\n- Change photo — PNG, JPEG, or WebP up to 2MB. The avatar falls back to initials when no photo is stored.\n- Display name — the name on the byline. It defaults to your account name.\n- Title — optional role, for example Credentialing coordinator.\n- Credentials — optional letters after your name, for example RN or MD.\n- Short bio — optional sentence or two under the byline. Do not enter patient information.",
    narration:
      "Set your display name, title, credentials, bio, and photo. This is the identity on articles you approve.",
  });

  await expect(
    page.getByText(/Show my name and photo on articles I review/),
  ).toBeVisible();
  await recorder.step({
    id: "consent",
    label: "Choose whether readers see your byline",
    screenshotFilename: "03-consent.png",
    caption:
      "Check Show my name and photo on articles I review and approve, then Save profile. When the box is off, your identity is never shown on a byline even if name and photo are filled in. Saving also refreshes the name in the header.",
    narration:
      "Readers only see your byline if you consent. Save profile to keep the change.",
  });

  await human.scrollIntoView(page.getByRole("button", { name: /Dark/ }));
  await recorder.step({
    id: "appearance",
    label: "Choose Light or Dark",
    screenshotFilename: "04-appearance.png",
    caption:
      "Under Appearance, choose Light or Dark for this browser. The choice is stored on the device only. Printing always uses the light palette. The navy search banner stays navy in both themes. The sun and moon control in the header is the same setting.",
    narration:
      "Appearance is Light or Dark for this device. Printing always uses the light palette.",
  });

  await human.scrollIntoView(page.locator("#inbox"));
  await recorder.step({
    id: "notifications",
    label: "Read notifications",
    screenshotFilename: "05-notifications.png",
    caption:
      "The Notifications card lists inbox items such as a category you follow publishing a new article, or an article you requested becoming available. Mark read clears one item. The bell in the header opens the same list; View all notifications jumps to this card. Follow updates on an article page is how you subscribe to that article's category.",
    narration:
      "Notifications is the same inbox as the bell in the header. Follow updates on an article to subscribe to its category.",
  });
});

function today(): string {
  return new Date().toISOString().slice(0, 10);
}
