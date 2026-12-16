# Design — online-spec-to-md

## Approach

Importing is a short pipeline. It runs in memory and touches the disk only once, at the end, when the user presses Save:

1. **Validate** the address (R1.3, R1.4).
2. **Fetch** the page over HTTP, with a timeout and a cancellation token (R2.1–R2.5).
3. **Extract** the main content from the HTML and drop the page furniture (R3.2, R2.6).
4. **Convert** the extracted DOM to GitHub-flavoured Markdown (R3.1, R3.3–R3.8, R3.11).
5. **Compose** the spec document from a spec header, a source line and the converted body (R3.9, R3.10), and suggest a name from the page title (R4.1, R4.2).
6. **Preview** the result in the Spec step, with a name the user can edit (R5.4, R4.3).
7. **Save** atomically: write into a hidden staging folder under `specs/`, then rename it into place (R4.5–R4.8).
8. **Refresh** the spec list and select the new spec (R5.1, R5.2).

Nothing is written before step 7, so cancelling at any earlier point (R1.5, AC-8) only has to stop the work in progress. There is nothing to clean up.

AngleSharp parses the HTML and runs no scripts. SmartReader, a .NET port of Mozilla's Readability, finds the article content. The HTML-to-Markdown step is our own small converter, not a general-purpose library. That way we control heading levels, absolute links, tables and the left-out notes exactly as the requirements ask.

Decisions on the open questions for this first version:

- **Pages behind a sign-in:** Paarde uses no credentials, API tokens or browser sessions. It detects that a page needs a sign-in and says so (R2.5). Sign-in flows for specific products stay a non-goal.
- **Product-specific APIs** (for example the Confluence REST API): not in this version. The fetcher sits behind `IWebPageFetcher`, so a Confluence-aware fetcher can be added later without changing extraction or conversion.
- **Which file:** the imported page becomes the spec's `requirements.md`, as an unapproved draft. That is the file name existing specs use (R4.6), and the Spec step already opens it (R3.9). The user reviews and approves it in the normal Requirements phase, or asks the agent to revise it into the R-numbered template. The import itself doesn't rewrite the content (non-goal).
- **Images:** kept as Markdown image links to their absolute original addresses. Nothing is downloaded (non-goal). Images with `data:` URIs are replaced by a left-out note.
- **Re-import:** importing again doesn't update an existing spec. Importing under an existing name is a folder conflict, handled by the confirmation in R4.7.

## Components and changes

### Paarde.Core: new `SpecImport` folder

| Component | Responsibility | Serves |
|---|---|---|
| `SpecImportAddress` | Trims the typed address and requires an absolute `Uri` with scheme `http` or `https` and a non-empty host. Returns the `Uri` or a validation message. | R1.3, R1.4 |
| `IWebPageFetcher` / `HttpWebPageFetcher` | Sends a GET with `HttpClient`, follows redirects, enforces the timeout and size cap, works out what kind of failure happened, and decodes the body using the response charset. | R2.1, R2.3–R2.5 |
| `SpecContentExtractor` | Parses the HTML, runs SmartReader to find the article element, then strips what's left of `nav`, `header`, `footer`, `aside`, `script`, `style`, `[role=navigation\|banner\|contentinfo\|complementary]` and common comment-thread containers. If Readability finds nothing, it falls back to `<main>`, then `[role=main]`, then `<body>`. Reports *no readable text* when no text is left. | R3.2, R2.6, AC-7 |
| `HtmlToMarkdownConverter` | Walks the extracted DOM and writes Markdown, following the rules below. | R3.1, R3.3–R3.8, R3.11 |
| `SpecNameSuggester` | Turns the page title into a kebab-case name, and checks names the user types. | R4.1, R4.2, R4.4 |
| `ImportedSpecComposer` | Builds the text of `requirements.md`: the spec heading, the source line and the converted body. | R3.9, R3.10 |
| `SpecFolderWriter` | Writes the spec folder atomically, replacing an existing one only when asked to. | R4.5–R4.8 |
| `SpecImportService` | Runs fetch, extract and convert to produce an `ImportedSpecDraft`, and saves it. One `CancellationToken` goes through every step. | R1.5, R2, R3, R4 |

Converter rules:

- **Headings (R3.3):** `h1`–`h6` become `#` headings. The document's own `#` is the spec heading, so the shallowest heading level in the content maps to `##`. Every other heading keeps its offset from that level, which preserves relative levels. A level past `######` is clamped to `######`.
- **Lists (R3.4):** `ul` becomes a `-` list and `ol` a `1.` list. Nested lists are indented by the width of the parent's marker, and `ol start` is kept. Checkbox list items become `- [ ]` or `- [x]`.
- **Tables (R3.5):** `table` becomes a GFM pipe table. The first row with `th` cells, or else the first row, becomes the header. `|` inside a cell is escaped, line breaks become `<br>`, and block content inside a cell is flattened to inline text. Cells with `colspan` or `rowspan` are repeated to fill the grid. A nested table is replaced with a left-out note.
- **Code (R3.6):** `pre` becomes a fenced block. The language is taken from `class="language-x"`, `lang-x`, `data-language` or Confluence's `brush:` syntax. If the code itself contains backticks, the fence is made longer. `code` outside `pre` becomes inline code, using enough backticks to contain its content.
- **Links (R3.7):** `a[href]` becomes `[text](absolute-url)`, resolved against `<base href>` when there is one, otherwise against the final URL after redirects. `javascript:` links and empty anchors keep only their text. In-page `#fragment` links stay as fragments.
- **Emphasis (R3.8):** `strong` and `b` become `**`, `em` and `i` become `*`, and `del`, `s` and `strike` become `~~`.
- **Other elements:** `img` becomes `![alt](absolute-url)`, `blockquote` becomes `>`, `hr` becomes `---`, and `br` becomes a hard line break. Characters that Markdown would read as syntax are escaped in plain text.
- **Left out (R3.11):** some elements can't be shown in Markdown: `iframe`, `object`, `embed`, `video`, `audio`, `canvas`, `svg`, form controls, Confluence macros (`ac:structured-macro`, `[data-macro-name]`, `.confluence-embedded-*`) and third-party embeds. Each one is replaced by a visible note, `> **[Left out on import: {what}]**`, naming the element or macro where it is known. Elements the converter doesn't recognise are unwrapped, so their children are converted rather than lost.

### Paarde.Presentation

- **`SpecImportViewModel`** (new) holds the import card's state and commands.
  - States: `EnteringAddress`, `Fetching`, `Previewing`, `Saving`, `Failed`.
  - Properties: `Address`, `SpecName`, `NameError`, `NameExists`, `ErrorMessage`, `SourceTitle`, `SourceUrl`, `PreviewBlocks` (the block model `MarkdownDocumentView` already renders) and `IsBusy`.
  - Commands: `ImportCommand` can run only when the address isn't blank and nothing is running (R1.3). `SaveCommand` can run only when the name is valid. `CancelCommand` cancels the token and closes the card (R1.5). `BackCommand` returns from the preview to the address.
  - Raises `Imported(string specName)` when the save succeeds.
- **`SpecStepViewModel`** (changed):
  - Owns `SpecImportViewModel Import` and adds `ImportFromUrlCommand` and `ShowImport`.
  - `ShowDescribe`, `ShowPicker` and `ShowWorkspace` take `ShowImport` into account, the same way they do for the New spec card.
  - On `Imported`, it reloads `Specs` the same way the New spec flow does after it creates a spec, and sets `SelectedSpec` to the new entry, which opens its workspace (R5.1, R5.2, AC-2).
  - The imported spec is an ordinary full spec with a draft Requirements phase, so Edit, Revise and Approve work unchanged (R5.3).
- **Spec list:** the code that lists the folders under `specs/` skips folders whose names start with `.`, so a staging folder never shows up as a spec.

### Paarde.Avalonia

- **`Views/SpecStepView.axaml`:**
  - An **Import from URL** button next to **+ New spec** in the picker row. A matching button goes in the button row of the *What do you want to build?* card, so the option is there whether or not the project has any specs yet (R1.1).
  - A new card bound to `Import`, shown when `ShowImport` is true:
    - **Address:** a `TextBox` with `AutomationProperties.Name="Spec web address"` and the watermark `https://…` (R1.2), plus **Import** (accent) and **Cancel**.
    - **Fetching:** *Importing {host}…* with an indeterminate `ProgressBar` and **Cancel** (R2.2).
    - **Preview:** the name `TextBox` (R4.3) with its validation message, and a notice when a spec with that name already exists. Below it, the page title and source address, then the converted document in a `MarkdownDocumentView` inside a `ScrollViewer` with a maximum height (R5.4). Buttons: **Save spec**, **Back** and **Cancel**.
    - **Errors:** a `ui:InfoBar` with `Severity="Error"` and a **Try again** action, in the same style as the bar shown when an agent draft fails.
- **Overwrite confirmation (R4.7):** shown through the existing `DialogService`: *A spec named {name} already exists. Replacing it removes these files: {list}.* The buttons are **Replace** and **Cancel**, with Cancel as the default. Cancel returns to the preview so the user can choose another name.
- **`App.axaml.cs`:** register `IWebPageFetcher` as a typed `HttpClient` (`AddHttpClient`) and register `SpecImportService`.

The Avalonia view comes first. Another front end can reuse the Core and Presentation pieces and only needs its own view.

## Data and interfaces

```csharp
// Paarde.Core.SpecImport
public sealed record FetchedPage(Uri RequestedUrl, Uri FinalUrl, string Html, string? ContentType);

public interface IWebPageFetcher
{
    Task<FetchedPage> FetchAsync(Uri url, CancellationToken ct); // throws SpecImportException
}

public enum SpecImportFailure
{
    InvalidAddress, Unreachable, Timeout, HttpStatus, AuthenticationRequired,
    NotHtml, TooLarge, NoReadableContent, InvalidName, AlreadyExists, SaveFailed
}

public sealed class SpecImportException : Exception
{
    public SpecImportFailure Failure { get; }
    public int? StatusCode { get; }
}

public sealed record ImportedSpecDraft(
    Uri SourceUrl, string PageTitle, string SuggestedName, string Body, int LeftOutCount);

public sealed class SpecImportService
{
    public Task<ImportedSpecDraft> ImportAsync(string address, CancellationToken ct);
    public string Compose(string name, ImportedSpecDraft draft);   // used for the preview and the save
    public Task SaveAsync(string specsRoot, string name, ImportedSpecDraft draft,
                          bool replaceExisting, CancellationToken ct);
    public bool SpecExists(string specsRoot, string name);
}
```

The composed `requirements.md` (R3.9, R3.10, AC-6):

```markdown
# Requirements — {name}

> Imported from [{page title}]({source url}) on {yyyy-MM-dd}. This is the page's own content; it hasn't been rewritten into the requirements template.

## {the page's top-level heading}
…
```

The preview is composed with the current name, and the document is composed again with the final name when it is saved.

Files written:

- `specs/{name}/requirements.md`: the composed document, in UTF-8 without a BOM, with LF line endings and a trailing newline.
- `specs/{name}/spec.json`: written by the same Core helper the New spec flow uses to create a full spec, with no phase approved. That keeps the file's format defined in one place.

Name suggestion (R4.1, R4.2):

1. Take the title from `og:title`, then `<title>`, then the first `h1`.
2. Drop a trailing site suffix after ` - `, ` – ` or ` | ` if text remains. For example, *Payment retries - Engineering - Confluence* becomes *Payment retries*.
3. Normalise to Unicode FormD and remove diacritics. Lowercase the result, replace each run of characters other than `[a-z0-9]` with `-`, and trim hyphens from both ends.
4. Cut the name to 60 characters at a hyphen. If nothing is left, use `imported-spec`.

If the suggested name already exists, the preview says so straight away, so the user can rename before saving.

Name validation (R4.4): a name must match `^[a-z0-9]+(-[a-z0-9]+)*$`, be at most 60 characters long, and not be a Windows device name (`con`, `prn`, `aux`, `nul`, `com1`–`com9`, `lpt1`–`lpt9`). The messages are *Enter a name for the spec.* and *Use lowercase letters, digits and single hyphens, for example payment-retries.*

Fetcher settings:

- Timeout: 30 seconds for the whole request.
- Body limit: 5 MB.
- Redirects: up to 10 are followed.
- Request headers: `User-Agent: Paarde/{version}` and `Accept: text/html,application/xhtml+xml`.
- No cookies or credentials are sent.
- Accepted content types: `text/html` and `application/xhtml+xml`.

Atomic save (R4.5–R4.8, AC-5, AC-8):

1. Validate the name. Resolve `target = specs/{name}` and check that its full path is a direct child of `specs/`, which rules out path traversal.
2. If `target` exists and the user hasn't confirmed a replace, throw `AlreadyExists`.
3. Create `specs/.import-{guid}/`, write both files into it, and flush them. Check the token one last time before anything moves.
4. Move the staging folder into place:
   - If `target` doesn't exist, rename the staging folder to `target`.
   - If it does exist (replace confirmed), rename `target` to `specs/.replaced-{name}-{guid}`, rename the staging folder to `target`, then delete the backup.
5. If anything fails, delete the staging folder, rename the backup back to `target` if it was moved, and throw `SaveFailed` with the operating system's message.

**Cancel** is disabled while Saving, because this step is only a few local file operations. A crash can leave staging or backup folders behind, so the next import tidies them up. It deletes stale `.import-*` folders. For a stale `.replaced-{name}-*` folder, it moves the backup back to `specs/{name}` if that folder is missing, and otherwise deletes the backup.

## Error handling

Every failure raises a `SpecImportException`. `SpecImportViewModel` turns it into a message and leaves nothing on disk.

| Situation | How it is detected | What the user sees | Serves |
|---|---|---|---|
| Address empty | `ImportCommand` can't run | Import button disabled | R1.3 |
| Address malformed or not http/https | `SpecImportAddress` | *That isn't a valid web address. Use a full address starting with http:// or https://.* | R1.4, AC-4 |
| DNS failure, connection refused, TLS error | `HttpRequestException` | *Couldn't reach {host}: {reason}.* | R2.3, AC-4 |
| Timeout | Linked timeout token fires while the user's token hasn't | *{host} didn't respond within 30 seconds.* | R2.3 |
| 401, 403, 407, or a redirect to a sign-in page | Status code; or the final URL path contains `login`, `signin`, `sso` or `auth`; or the extracted content holds a password field | *This page requires you to sign in, and Paarde can't sign in for you. Make the page public, or copy its content into a new spec.* | R2.5 |
| Any other 4xx or 5xx | Status code | *The server returned {code} {reason phrase}.* | R2.4, AC-4 |
| Not HTML | `Content-Type` | *The address returned {content type}, not a web page.* | R2.6 |
| Body over 5 MB | Bytes counted while reading | *The page is larger than 5 MB.* | R2.1 |
| No readable text | `SpecContentExtractor` | *The page has no readable text. Pages that build their content with JavaScript, such as Notion or Google Docs, may need to be exported or copied in by hand.* | R2.6 |
| Invalid name | `SpecNameSuggester.Validate` | Inline message under the name; Save disabled | R4.4 |
| Name already exists | `SpecExists`, then `AlreadyExists` on save | Notice in the preview, then the Replace dialog | R4.7, AC-5 |
| Write or rename fails | Any `IOException` or `UnauthorizedAccessException` during the save | *Couldn't save the spec: {message}. Nothing was saved.* | R4.8 |
| User cancels | `OperationCanceledException` while the user's token is cancelled | Card closes without a message | R1.5, AC-8 |

Failures are logged through `ILogger`. Only the host and path are logged, never the query string, because wiki links can carry tokens.

## Testing

Unit tests in Paarde.Core.Tests, in a new `SpecImport` folder, with HTML fixtures in `TestData/SpecImport/`:

- **`SpecImportAddressTests`:** empty and whitespace-only input, `ftp://`, `file:///`, `example.com` without a scheme, a bare `http://`, valid http and https addresses with ports, and an IDN host.
- **`HttpWebPageFetcherTests`** with a stub `HttpMessageHandler`: 200 HTML; 404 and 500 with the status in the message; 401 and 403; a redirect to a login page; a timeout compared with a user cancellation; `HttpRequestException`; a non-HTML content type; an oversized body; an ISO-8859-1 charset.
- **`SpecContentExtractorTests`:** a generic documentation page, a saved Confluence page, a MediaWiki page and a blog page with comments. Each checks that text from the navigation, footer, sidebar and comments is missing (AC-7) and the body is present. An empty single-page-app shell must give `NoReadableContent`.
- **`HtmlToMarkdownConverterTests`:** one test per rule:
  - headings: relative levels and the clamp at level 6;
  - lists: nested `ul`/`ol` and `ol start`;
  - tables: header detection, escaped pipes, `colspan`;
  - code: fences around code containing backticks, languages, inline code;
  - links: relative, absolute, `javascript:` and fragment links;
  - emphasis and images;
  - left-out notes for an iframe and a Confluence macro;
  - unknown elements being unwrapped.

  A golden-file test converts a page that has a title, headings, lists, a table and a code block, and compares the output with an expected `.md` file (AC-1).
- **`SpecNameSuggesterTests`:** site-suffix stripping, diacritics, punctuation, the length cut, the `imported-spec` fallback, and rejection of uppercase letters, double hyphens and device names.
- **`ImportedSpecComposerTests`:** the source link is present (AC-6), and the composed document loads through the spec reader the Spec step uses, without errors (AC-3, R3.9).
- **`SpecFolderWriterTests`** in a temporary directory:
  - a new folder is created correctly;
  - an existing folder without confirmation throws and is left byte-for-byte unchanged (AC-5);
  - a confirmed replace succeeds;
  - failures injected while writing and while renaming leave no staging folder and restore the original (R4.8);
  - a cancellation before the rename leaves `specs/` unchanged (AC-8);
  - path traversal is rejected;
  - stale staging folders are cleaned up.

  To inject failures, the writer goes through a small file-system abstraction.

Tests in Paarde.Presentation, with a fake `SpecImportService`:

- Import is disabled while the address is empty.
- State changes: entering an address, fetching, previewing, saving, and failing.
- Cancelling while fetching cancels the token and leaves no draft.
- A changed name re-composes the preview.
- `SpecStepViewModel` reloads `Specs` and selects the imported spec (R5.1, R5.2).

UI tests in the existing headless suite, against an `HttpListener` on 127.0.0.1 that serves the fixtures:

- Import from URL, preview and Save. The test checks that `specs/{name}/requirements.md` exists and that the spec is listed and selected (AC-1, AC-2).
- A 404 address shows the error and creates no folder (AC-4).
- Cancelling during a deliberately slow response leaves `specs/` unchanged (AC-8).

Manual checks: a public Confluence page, a GitHub README page and a public Notion page. The Notion page is expected to give the R2.6 message or only partial content.

## Risks

- **Extraction quality varies by site.** Readability can pick the wrong container or keep some furniture. Mitigation: the fallback chain, a preview before saving, and **Back** to try another address. The user can also edit the document afterwards (R5.3).
- **JavaScript-rendered pages** (Notion, Google Docs, some Confluence Cloud views) serve little HTML without a browser. They give the R2.6 message rather than a poor spec. Fetchers for specific products are the natural follow-up.
- **Sign-in detection is a heuristic.** Some sites answer 200 with a login form. Checking for a password field and the preview reduce the chance of saving a login page, but can't rule it out.
- **GFM tables can't hold block content or merged cells.** Flattening them loses some structure. Nested tables get a left-out note.
- **Clamping headings at level 6** merges the deepest levels on pages that use all six heading levels.
- **New dependencies:** AngleSharp (MIT) and SmartReader (Apache-2.0) need a licence and maintenance check. SmartReader can be dropped, because the fallback chain works without it, at the cost of more page furniture getting through.
- **Staging folders under `specs/`** may be seen briefly by git, file watchers or the Explorer tree. Their names start with `.`, the spec list skips them, and they are removed when the save finishes or during the next import's cleanup.
- **Replace deletes the whole existing folder,** including any `design.md` and `tasks.md`. The confirmation lists the files that will be removed, and Cancel is the default.
- **Fetching arbitrary addresses from the desktop app:** only http and https are allowed. No scripts run, no cookies or credentials are sent, the size and number of redirects are capped, and links in the converted document are never followed.
- **Spec reader compatibility:** if the reader expects headings an imported page doesn't have, the composer test (AC-3) catches it before release.
