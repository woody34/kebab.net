import { accounts } from "../support/env.ts";
import { human } from "../support/humanize.ts";
import { demoAccountButton, fillCredentials, submitLogin } from "../support/login.ts";
import { expect, test } from "../support/recorder.ts";

test("captures Access the knowledge base", async ({ page, docs }) => {
  const recorder = await docs.begin({
    title: "Access the knowledge base",
    audience: "Everyone with a kebab account",
    slug: "access-the-knowledge-base",
    category: "Getting Started",
    tags: ["getting-started", "reader"],
    version: "1.0",
    lastReviewed: today(),
    overview:
      "Sign in, learn what each section of the knowledge base is for, and open a published article.",
    prerequisites: [
      "A kebab account. There is no anonymous or public knowledge base.",
      "The knowledge base URL for your tenant.",
    ],
    complianceNote:
      "Do not type patient names, record numbers, or other PHI into search, article requests, or the Send feedback form.",
    whatsNext:
      "Set the name and photo that appear on articles you review in Configure your profile. Reviewers continue with Complete a review.",
    relatedSlugs: ["complete-a-review", "configure-your-profile"],
  });

  await page.goto("/login");
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  await fillCredentials(page, accounts.reader);
  await expect(demoAccountButton(page, accounts.reader)).toBeVisible();
  await recorder.step({
    id: "sign-in",
    label: "Sign in",
    screenshotFilename: "01-sign-in.png",
    caption:
      "Open the knowledge base URL and sign in with the email and password for your kebab account. Development builds list sample accounts under the form — click a row to sign in as that role. After sign-in you land on Knowledge Base.",
    narration:
      "Open the knowledge base and sign in with your kebab account. There is no public anonymous view.",
  });

  await submitLogin(page, accounts.reader);
  await expect(page.getByRole("heading", { name: "Articles", exact: true })).toBeVisible();
  await recorder.step({
    id: "primary-nav",
    label: "Read the primary navigation",
    screenshotFilename: "02-primary-nav.png",
    caption:
      "The bar at the top is the primary navigation. Which links you see depends on your role.\n\n- Knowledge Base — published how-to articles, grouped by category. Every signed-in account can open this.\n- Review — the queue of proposals waiting for a human verdict, plus approved drafts waiting to publish. Reviewers and admins only.\n- Feedback — private reader notes and article requests from zero-result searches. Admins only. Redact anything that contains patient information.\n- Settings — your reviewer identity, Light/Dark appearance, and the full notifications list.\n- Control — labels, logo, and chrome for this knowledge base. Root only.\n\nThe bell opens recent notifications. The sun/moon control switches theme for this device. Sign out ends the session. A Stale chip on a listing or article means the generating test is failing or skipped — freshness comes from that check, not a calendar.",
    narration:
      "The top bar is the primary navigation. Knowledge Base is for every signed-in account. Review is for reviewers. Feedback is for admins. Settings is your profile. Control is for root.",
  });

  await human.click(page.getByRole("button", { name: /Search the knowledge base/ }));
  await expect(
    page.getByRole("dialog", { name: "Search the knowledge base" }),
  ).toBeVisible();
  await human.fill(page.getByPlaceholder("Search articles…"), "credential");
  await expect(page.getByRole("option").first()).toBeVisible();
  await recorder.step({
    id: "search",
    label: "Search from the navy banner",
    screenshotFilename: "03-search.png",
    caption:
      "The navy banner stays at the top of every page. On the home page it is a large Search the knowledge base field; on other pages it shrinks to a Search button. Click it or press ⌘K (Ctrl+K on Windows and Linux).\n\nType to filter published articles by title, category, or slug. Arrow keys move the highlight, Enter opens the article, Esc closes the palette. If nothing matches, choose Request this article — you are notified when the requested topic publishes.",
    narration:
      "Search from the navy banner, or press command K. If nothing matches, you can request a new article.",
  });
  await human.press(page, "Escape");

  await expect(page.getByRole("tab", { name: "All" })).toBeVisible();
  await expect(page.locator("a.list-row").first()).toBeVisible();
  await recorder.step({
    id: "browse",
    label: "Browse categories and saved articles",
    screenshotFilename: "04-browse.png",
    caption:
      "The home page lists published articles under category headings. The left rail is the same list: expand or collapse a category, then open an article.\n\nAll shows every published article. Saved shows only articles you bookmarked with Save on the article page. A Stale chip means the generating test is failing or skipped.",
    narration:
      "Browse by category on the left, or switch to Saved for articles you bookmarked.",
  });

  await human.click(page.locator("a.list-row").first());
  await expect(page.locator("h1.article-title")).toBeVisible();
  await recorder.step({
    id: "article",
    label: "Open an article and read each section",
    screenshotFilename: "05-article.png",
    fullPage: true,
    caption:
      "An article page has a fixed set of sections, top to bottom.\n\n- Breadcrumb and All articles — back to the listing.\n- Follow updates — subscribe to the article's category. New publishes in that category appear in your notifications.\n- Save — bookmark the article for the Saved filter on the home page.\n- Print — records a print event, then opens the browser print dialog. Print output is always the light palette and hides chrome.\n- Title, category, version, reviewed date, freshness chip (Verified, Current, or Stale), and document id.\n- Reviewed and approved by — the reviewer's name and photo, only if they consented on Settings.\n- What changed in this release — sections that differ from the previous published version.\n- Version history — earlier published revisions.\n- Body — overview, prerequisites, numbered steps with screenshots, then any compliance note and What's next.\n- Was this article helpful? — Yes or No.\n- Send feedback — a private note to the documentation team. Do not include patient information.",
    narration:
      "Each article has follow, save, and print, then the body, then helpfulness and a private feedback form.",
  });

});

function today(): string {
  return new Date().toISOString().slice(0, 10);
}
