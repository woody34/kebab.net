# kebab

A white-label living-documentation knowledge base. Capture runs from
deterministic end-to-end tests become articles, move through a
pull-request-style review, and publish to readers. Freshness comes from CI
verification, not a calendar.

This tree is the **.NET 8 + Angular 19** port of the Clio / Rust kebab
product. The ingest contract, validation messages, Markdown bytes, status
labels, and role gates match the reference implementation.

## Layout

```
src/Kebab.Domain            framework-free entities, state machine, ports
src/Kebab.Contract          steps.json validation + byte-exact Markdown
src/Kebab.Application       ingest, workflow, reader, records
src/Kebab.Infrastructure.*  in-memory + Mongo adapters, assets, auth
src/Kebab.Api               composition root + HTTP
web/                        Angular reader, review, and account surfaces
tests/                      domain, contract, application, HTTP
```

Persistence documents, domain entities, and API DTOs are separate types.

## Run locally

```bash
cp .env.example .env
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
dotnet run --project src/Kebab.Api
```

The API listens on `http://127.0.0.1:3000` when `ASPNETCORE_URLS` is set as
in `.env.example`. Machine tokens:

- ingest / verification: `dev-ingest-token`
- publish: `dev-publish-token` (the ingest token must not authorize publish)

Human sessions (static map): `dev-reader`, `dev-reviewer`, `dev-admin`.

Frontend dev server, proxying `/api`, `/config.json`, and `/assets`:

```bash
cd web
npm install
npm start
```

Production serves the Angular build as static files from the API. After
`npm run build` in `web/`, `dotnet build` copies `web/dist/kebab-web/browser/`
into `src/Kebab.Api/wwwroot/` when that folder exists.

## Tests

```bash
dotnet test kebab.sln
cd web && npm test
```

Gates: warnings-as-errors, golden Markdown files, first-offender validator
messages, the six-status transition matrix, HTTP content-type / zip / role
gates, repository parity between the in-memory and Mongo adapters, and a
frontend check that article bodies drop inline HTML before any tags are
injected.

## Configuration

See `.env.example`. Tenant identity (`GET /config.json`) is runtime
configuration: app title, logo text, document-id prefix, support contact, and
complete light/dark palettes. Unnamed tokens keep the bundled defaults so a
partial override cannot leave text the color of its background.
