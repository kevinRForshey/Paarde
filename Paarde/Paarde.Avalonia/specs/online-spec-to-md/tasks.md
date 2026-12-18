# Tasks — online-spec-to-md

## Tasks

### Core types and address validation

- [x] T1 Check the licences of AngleSharp (MIT) and SmartReader (Apache-2.0), add both packages to Paarde.Core, and create the `SpecImport` folder with `SpecImportFailure`, `SpecImportException` (with `Failure` and `StatusCode`), `FetchedPage` and `ImportedSpecDraft` as defined in the design _(R2.1, R3.1)_
- [x] T2 Add `SpecImportAddress`: trim the input, return a validation message for empty input, and accept only absolute `http`/`https` URIs with a non-empty host; any other input returns *That isn't a valid web address. Use a full address starting with http:// or https://.* _(R1.3, R1.4)_
  - Done 2026-12-17: `Paarde.Core/SpecImport/SpecImportAddress.cs`, `TryParse` plus `InvalidAddressMessage`; empty input gets its own `EmptyAddressMessage`. Fixes the build broken by T2.1 landing first.
  - [x] T2.1 Test `SpecImportAddress` with empty and whitespace-only input, `ftp://`, `file:///`, `example.com` without a scheme, a bare `http://`, http and https addresses with ports, and an IDN host _(R1.3, R1.4, AC-4)_
    - Done 2026-12-17: `Paarde.Core.Tests/SpecImport/SpecImportAddressTests.cs`. Expects T2 to provide `SpecImportAddress.TryParse(string?, out Uri?, out string?)` and `SpecImportAddress.InvalidAddressMessage`; the tests won't compile until T2 is built.

### Fetching the page

- [x] T3 Add `IWebPageFetcher` and `HttpWebPageFetcher`: send a GET with `User-Agent: Paarde/{version}` and `Accept: text/html,application/xhtml+xml`, send no cookies or credentials, follow up to 10 redirects, and return a `FetchedPage` with the final URL and the body decoded using the response charset _(R2.1)_
- [ ] T4 Enforce the fetcher limits: a 30-second timeout for the whole request through a linked token, a 5 MB body cap counted while reading (`TooLarge`), and only `text/html` or `application/xhtml+xml` content types (`NotHtml`) _(R2.1, R2.3, R2.6)_
- [ ] T5 Classify fetch failures: `HttpRequestException` becomes `Unreachable`; the timeout token firing becomes `Timeout`; a cancelled user token rethrows `OperationCanceledException`; 401, 403, 407 or a final URL path containing `login`, `signin`, `sso` or `auth` becomes `AuthenticationRequired`; any other 4xx or 5xx becomes `HttpStatus` with the status code _(R1.5, R2.3, R2.4, R2.5)_
  - [ ] T5.1 Test `HttpWebPageFetcher` with a stub `HttpMessageHandler`: 200 HTML, 404 and 500 with the status code, 401 and 403, a redirect to a login page, a timeout compared with a user cancellation, `HttpRequestException`, a non-HTML content type, an oversized body and an ISO-8859-1 charset _(R1.5, R2.1, R2.3, R2.4, R2.5, AC-4)_

### Extracting the spec content

- [ ] T6 Add `SpecContentExtractor`: parse the HTML with AngleSharp without running scripts, find the article with SmartReader, and fall back to `<main>`, then `[role=main]`, then `<body>` when Readability finds nothing _(R3.1, R3.2)_
- [ ] T7 Strip the remaining page furniture from the extracted content: `nav`, `header`, `footer`, `aside`, `script`, `style`, `[role=navigation|banner|contentinfo|complementary]` and common comment-thread containers _(R3.2)_
- [ ] T8 Report `NoReadableContent` when no text is left after extraction, and `AuthenticationRequired` when the extracted content contains a password field _(R2.5, R2.6)_
  - [ ] T8.1 Add HTML fixtures under `TestData/SpecImport/` (a documentation page, a saved Confluence page, a MediaWiki page, a blog page with comments and an empty single-page-app shell). Test that navigation, footer, sidebar and comment text is missing and the body is present, and that the empty shell gives `NoReadableContent` _(R2.6, R3.2, AC-7)_

### Converting to Markdown

- [ ] T9 Add `HtmlToMarkdownConverter` with the DOM walk for paragraphs, `blockquote` (`>`), `hr` (`---`), `br` (hard line break) and escaping of Markdown syntax characters in plain text. Unknown elements are unwrapped so their children are still converted _(R3.1)_
- [ ] T10 Convert `h1`–`h6` so the shallowest heading level in the content becomes `##`, other headings keep their offset from it, and levels past `######` are clamped to `######` _(R3.3)_
- [ ] T11 Convert `ul` to `-` lists and `ol` to `1.` lists, indent nested lists by the width of the parent's marker, keep `ol start`, and turn checkbox items into `- [ ]` or `- [x]` _(R3.4)_
- [ ] T12 Convert `table` to a GFM pipe table: use the first row with `th` cells (or else the first row) as the header, escape `|` in cells, turn line breaks into `<br>`, flatten block content to inline text, repeat `colspan`/`rowspan` cells to fill the grid, and replace nested tables with a left-out note _(R3.5, R3.11)_
- [ ] T13 Convert `pre` to fenced code blocks, taking the language from `language-x`, `lang-x`, `data-language` or Confluence's `brush:`. Lengthen the fence when the code contains backticks, and convert inline `code` with enough backticks to contain its content _(R3.6)_
- [ ] T14 Convert `a[href]` to `[text](absolute-url)`, resolved against `<base href>` or else the final URL. Keep only the text of `javascript:` links and empty anchors, keep `#fragment` links as fragments, and convert `img` to `![alt](absolute-url)`, replacing `data:` images with a left-out note _(R3.7, R3.11)_
- [ ] T15 Convert `strong`/`b` to `**`, `em`/`i` to `*`, and `del`/`s`/`strike` to `~~` _(R3.8)_
- [ ] T16 Replace `iframe`, `object`, `embed`, `video`, `audio`, `canvas`, `svg`, form controls, Confluence macros (`ac:structured-macro`, `[data-macro-name]`, `.confluence-embedded-*`) and third-party embeds with `> **[Left out on import: {what}]**`, naming the element or macro where it is known, and count the notes for `LeftOutCount` _(R3.11)_
  - [ ] T16.1 Test each converter rule: relative heading levels and the level-6 clamp, nested `ul`/`ol` and `ol start`, table header detection, escaped pipes and `colspan`, fences around code with backticks, code languages and inline code, relative, absolute, `javascript:` and fragment links, emphasis, images, left-out notes for an iframe and a Confluence macro, and unwrapping of unknown elements _(R3.1, R3.3, R3.4, R3.5, R3.6, R3.7, R3.8, R3.11)_
  - [ ] T16.2 Add a golden-file test that converts a page with a title, headings, lists, a table and a code block and compares the output with an expected `.md` file _(R3.1, R3.3, R3.4, R3.5, R3.6, AC-1)_

### Naming the spec

- [ ] T17 Add `SpecNameSuggester.Suggest`: take the title from `og:title`, then `<title>`, then the first `h1`; drop a trailing site suffix after ` - `, ` – ` or ` | `; remove diacritics, lowercase the text, replace runs of other characters with `-`, trim hyphens, cut to 60 characters at a hyphen, and fall back to `imported-spec` _(R4.1, R4.2)_
- [ ] T18 Add `SpecNameSuggester.Validate`: require `^[a-z0-9]+(-[a-z0-9]+)*$`, at most 60 characters and no Windows device name, with the messages *Enter a name for the spec.* and *Use lowercase letters, digits and single hyphens, for example payment-retries.* _(R4.2, R4.4)_
  - [ ] T18.1 Test site-suffix stripping, diacritics, punctuation, the length cut, the `imported-spec` fallback, and rejection of empty names, uppercase letters, double hyphens and device names _(R4.1, R4.2, R4.4)_

### Composing the document

- [ ] T19 Add `ImportedSpecComposer`: build `requirements.md` from `# Requirements — {name}`, the `> Imported from [{page title}]({source url}) on {yyyy-MM-dd}.` source line and the converted body, in UTF-8 without a BOM, with LF line endings and a trailing newline _(R3.9, R3.10)_
  - [ ] T19.1 Test that the composed document contains the source link and loads without errors through the spec reader the Spec step uses _(R3.9, R3.10, AC-3, AC-6)_

### Saving the spec folder

- [ ] T20 Add a small file-system abstraction for creating, writing, flushing, renaming and deleting files and folders, so tests can inject failures _(R4.8)_
- [ ] T21 Add `SpecFolderWriter`. It validates the name, checks that `specs/{name}` is a direct child of `specs/`, and throws `AlreadyExists` when the folder exists and no replace was confirmed. It writes `requirements.md` and `spec.json` (through the helper the New spec flow uses, with no phase approved) into `specs/.import-{guid}/`, checks the token, and renames the staging folder into place _(R1.5, R4.4, R4.5, R4.6, R4.7)_
- [ ] T22 Support a confirmed replace: move the existing folder to `specs/.replaced-{name}-{guid}`, rename the staging folder into place, then delete the backup _(R4.7)_
- [ ] T23 On any failure, delete the staging folder, restore the backup if it was moved, and throw `SaveFailed` with the operating system's message _(R4.8)_
- [ ] T24 Before each import, delete stale `.import-*` folders. For each stale `.replaced-{name}-*` backup, move it back to `specs/{name}` if that folder is missing, and otherwise delete it _(R4.8)_
- [ ] T25 Make the code that lists spec folders skip folders whose names start with `.` _(R5.1)_
  - [ ] T25.1 Test `SpecFolderWriter` in a temporary directory: a new folder is created; an existing folder without confirmation throws and stays byte-for-byte unchanged; a confirmed replace succeeds; injected write and rename failures leave no staging folder and restore the original; cancelling before the rename leaves `specs/` unchanged; path traversal is rejected; stale folders are cleaned up _(R1.5, R4.5, R4.6, R4.7, R4.8, AC-5, AC-8)_
  - [ ] T25.2 Test that a `.import-*` folder under `specs/` doesn't appear in the spec list _(R5.1)_

### Import service

- [ ] T26 Add `SpecImportService` with `ImportAsync` (validate, fetch, extract, convert and suggest a name, producing an `ImportedSpecDraft`), `Compose`, `SaveAsync` and `SpecExists`. Pass one `CancellationToken` through every step, and log failures with only the host and path, never the query string _(R1.5, R2.1, R3.1, R4.1, R4.5)_
  - [ ] T26.1 Test `SpecImportService` with a fake fetcher: a successful import gives a draft with the suggested name, each failure surfaces as a `SpecImportException`, and a cancelled token stops the import with nothing written _(R1.5, R2.3, R2.6, R4.1)_

### Presentation

- [ ] T27 Add `SpecImportViewModel` with the `EnteringAddress`, `Fetching`, `Previewing`, `Saving` and `Failed` states, the `Address`, `SourceTitle`, `SourceUrl`, `ErrorMessage` and `IsBusy` properties, and an `ImportCommand` that can run only when the address isn't blank and nothing is running _(R1.2, R1.3, R2.2)_
- [ ] T28 Map each `SpecImportFailure` to the user message in the design's error table, including the host, status code and reason phrase where they apply _(R1.4, R2.3, R2.4, R2.5, R2.6, R4.8)_
- [ ] T29 Add the preview: `SpecName` starts as the suggested name; editing it re-composes `PreviewBlocks` and updates `NameError` and `NameExists`; `SaveCommand` runs only for a valid name; `BackCommand` returns to the address _(R4.1, R4.3, R4.4, R4.7, R5.4)_
- [ ] T30 When saving to an existing name, ask for confirmation through the dialog service, listing the files that will be removed, with **Replace** and **Cancel** (the default). Cancel returns to the preview. Raise `Imported(specName)` when the save succeeds _(R4.7)_
- [ ] T31 Add `CancelCommand`, which cancels the token, discards the draft and closes the card, and is disabled while saving _(R1.5)_
- [ ] T32 Change `SpecStepViewModel`: own `Import`, add `ImportFromUrlCommand` and `ShowImport`, take `ShowImport` into account in `ShowDescribe`, `ShowPicker` and `ShowWorkspace`, and on `Imported` reload `Specs` and select the new spec, so its workspace opens as a full spec with a draft Requirements phase _(R1.1, R5.1, R5.2, R5.3)_
  - [ ] T32.1 Test with a fake service: Import is disabled for an empty address; the state moves through fetching, previewing, saving and failing; cancelling while fetching cancels the token and leaves no draft; a changed name re-composes the preview; `SpecStepViewModel` reloads `Specs` and selects the imported spec _(R1.3, R1.5, R2.2, R4.3, R5.1, R5.2, R5.4, AC-2)_

### Avalonia view

- [ ] T33 Add an **Import from URL** button next to **+ New spec** in the picker row and in the button row of the *What do you want to build?* card _(R1.1)_
- [ ] T34 Add the import card bound to `Import`, shown when `ShowImport` is true. It has the address `TextBox` (`AutomationProperties.Name="Spec web address"`, watermark `https://…`) with **Import** and **Cancel**, and a fetching state with *Importing {host}…*, an indeterminate `ProgressBar` and **Cancel** _(R1.2, R1.5, R2.2)_
- [ ] T35 Add the preview state: the name `TextBox` with its validation message and the existing-name notice, the page title and source address, the document in a `MarkdownDocumentView` inside a `ScrollViewer` with a maximum height, and **Save spec**, **Back** and **Cancel** _(R4.3, R4.4, R4.7, R5.4)_
- [ ] T36 Add the error `ui:InfoBar` with `Severity="Error"` and a **Try again** action, styled like the bar shown when an agent draft fails _(R2.3, R2.4, R2.5, R2.6, R4.8)_
- [ ] T37 Show the Replace confirmation through the existing `DialogService` with the message *A spec named {name} already exists. Replacing it removes these files: {list}.* _(R4.7)_
- [ ] T38 Register `IWebPageFetcher` as a typed `HttpClient` (`AddHttpClient`) and register `SpecImportService` in `App.axaml.cs` _(R2.1)_
  - [ ] T38.1 Add headless UI tests against an `HttpListener` on 127.0.0.1 that serves the fixtures: importing, previewing and saving creates `specs/{name}/requirements.md` and the spec is listed and selected; a 404 address shows the error and creates no folder; cancelling during a slow response leaves `specs/` unchanged _(R1.5, R2.4, R5.1, R5.2, AC-1, AC-2, AC-4, AC-8)_
- [ ] T39 Check by hand with a public Confluence page, a GitHub README page and a public Notion page, and confirm that an imported spec can be opened, edited and approved like any other spec _(R2.6, R3.2, R5.3)_
