# Requirements — online-spec-to-md

## Context

Teams often write feature specs in wiki tools such as Confluence, Notion, SharePoint or Google Docs, not in the repository. Today Paarde can only work with specs that already exist as Markdown files in a folder under `specs/`, so someone has to copy a web-hosted spec into the project's format by hand. That is slow, easy to get wrong, and puts people off using specs they already have.

This feature lets the user give the spec document selection step the address of a web page that holds a spec. Paarde turns that page into a Markdown spec that follows the project's existing conventions and saves it in its own folder named after the spec, the same way current specs are stored. From then on it is handled like any other spec in the project.

## Requirements

### R1 — Entering a web address

- **R1.1** The spec document selection step offers a way to import a spec from a web address, alongside the existing ways to pick a spec.
- **R1.2** The user can type or paste a web address (URL) into that option.
- **R1.3** The import can't start while the address field is empty.
- **R1.4** An address that isn't a well-formed `http` or `https` URL is rejected with a message saying the address is invalid, and nothing is fetched.
- **R1.5** The user can cancel the import before it finishes, and cancelling leaves no new files or folders behind.

### R2 — Retrieving the page

- **R2.1** Paarde retrieves the content of the page at the given address.
- **R2.2** While the page is being retrieved, the user sees that the import is in progress.
- **R2.3** If the page can't be reached (network error, unknown host, timeout), the user sees a message saying so and no spec is created.
- **R2.4** If the server returns an error status (for example 404 or 500), the user sees a message that includes the status, and no spec is created.
- **R2.5** If the page needs the user to sign in and Paarde can't access it, the user sees a message saying the page requires authentication, and no spec is created.
- **R2.6** If the page has no readable text content, the user sees a message saying so and no spec is created.

### R3 — Converting to the project's spec format

- **R3.1** The spec content of the page is converted to Markdown.
- **R3.2** Site navigation, headers, footers, sidebars, comments and other page furniture that isn't part of the spec are left out of the result.
- **R3.3** The page's heading structure is kept as Markdown headings, at the same relative levels.
- **R3.4** Bulleted and numbered lists are kept as Markdown lists, including nesting.
- **R3.5** Tables are kept as Markdown tables.
- **R3.6** Code blocks and inline code are kept as Markdown code.
- **R3.7** Links are kept as Markdown links that point to their absolute addresses.
- **R3.8** Bold, italic and strikethrough text keep their emphasis in Markdown.
- **R3.9** The resulting document follows the structure the project uses for spec documents, so Paarde's existing spec reader can open it without errors.
- **R3.10** The resulting document records the address it was imported from.
- **R3.11** Content that can't be converted cleanly (for example embedded macros or widgets) is replaced with a visible note marking where something was left out, not dropped silently.

### R4 — Naming and saving the spec

- **R4.1** Paarde suggests a spec name based on the page title.
- **R4.2** The suggested name follows the project's naming convention for spec folders: lowercase words separated by hyphens.
- **R4.3** The user can change the suggested name before the spec is saved.
- **R4.4** A name that is empty or can't be used as a folder name is rejected with a message, and nothing is saved.
- **R4.5** The converted spec is saved in a new folder under the project's `specs/` directory, named after the spec.
- **R4.6** The spec document's file name inside that folder follows the convention existing specs use.
- **R4.7** If a spec folder with that name already exists, the user is told, and existing files are never overwritten without the user explicitly confirming it.
- **R4.8** If saving fails, the user sees a message saying so, and no half-written spec folder is left behind.

### R5 — Using the imported spec

- **R5.1** Once the import succeeds, the new spec shows up in the spec document selection list.
- **R5.2** Once the import succeeds, the newly imported spec is selected, so the user can carry on with the flow.
- **R5.3** An imported spec can be opened, read and edited like any spec created in the project.
- **R5.4** The user can preview the converted document before or right after it is saved.

## Acceptance criteria

- **AC-1** Given a public web page with a title, headings, lists, a table and a code block, importing its address creates `specs/{name}/` with a Markdown spec in which each of those elements appears in Markdown form.
- **AC-2** The imported spec appears in the spec document selection list and is selected without restarting Paarde.
- **AC-3** Paarde's existing spec reader opens the imported document without errors.
- **AC-4** Importing an invalid address, an unreachable address, or a page that returns 404 shows a clear error and creates no folder or file.
- **AC-5** Importing a page whose suggested name matches an existing spec folder doesn't overwrite that folder unless the user confirms it.
- **AC-6** The imported document contains the source address.
- **AC-7** Navigation menus and footers from the source page don't appear in the imported document.
- **AC-8** Cancelling during an import leaves the `specs/` directory unchanged.

## Non-goals

- Keeping the imported spec in sync with the web page after import; re-importing is a manual action.
- Writing changes back to the original web page or wiki.
- Reading specs from local files in non-Markdown formats such as .docx or PDF.
- Importing several pages at once, or following links to import child pages.
- Downloading images or attachments into the spec folder.
- Rewriting the content into the requirements template (R-numbers, acceptance criteria); the import keeps the page's own content and structure.
- Building sign-in flows for specific wiki products in this first version.

## Open questions

- How should Paarde get at pages that need a sign-in (for example private Confluence spaces)? Options include API tokens, the user's browser session, or asking the user to export the page first.
- Should a product-specific route (such as the Confluence REST API) be used when one is available, for better results than plain HTML?
- Should the imported page become the spec's `requirements.md`, or a separate source document that the requirements are later written from?
- Should images be linked to their original addresses or left out with a note?
- Should importing again from the same address be able to update an existing imported spec?