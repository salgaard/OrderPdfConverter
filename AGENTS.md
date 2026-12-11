# Supplier PDF Converter — project instructions for Codex

This file is the initial project brief and the main source of truth for the MVP. Read it before changing files. Implement the project in phases; do not try to build every feature in one large step.

## 1. Product goal

Build a small, local Windows desktop application that converts recurring customer order PDFs into supplier-ready PDFs.

The user receives the source documents as PDFs by email. The PDFs contain selectable text (they are not simply scans). There are two document labels/types in use:

- Purchase order (`Indkøbsordre`)
- Return order (`Returordre`)

**Both document types use the same page layout, headers, table columns, and price positions.** They can contain one or many pages. Treat them as one document format and use one shared layout profile and one processing pipeline. Do not create separate order and return-order templates unless actual sample PDFs prove that a difference is necessary.

The user's current manual process removes the financial information before sending the document to the supplier. The application should automate this, while allowing a supplier note to be added to each order line.

The application is intended for one recurring customer format first. Keep it easy to extend later, but do not over-engineer the MVP.

## 2. Main workflow

1. The user drops a PDF onto the application, or selects it using an Open File button.
2. The app analyses the PDF and identifies the recurring document layout and its order lines.
3. It creates a supplier version by removing the financial columns and financial summary from every relevant page.
4. It displays the supplier version in the application.
5. In the space where the prices were removed, the user can type an optional note for each individual order line. The note field must be visually aligned with the corresponding line in the PDF.
6. The user reviews the pages and saves a new PDF.

The original file must never be modified. The exported filename should default to `<original-filename>_supplier.pdf`. The user chooses where to save it.

Do not add email sending, Outlook integration, cloud upload, accounts, a database, or a server in the MVP.

## 3. UI decisions

Use one simple WPF window that changes state after a PDF is loaded:

- **Empty state:** a clear drag-and-drop area, plus a button to browse for a PDF.
- **Document editing state:** show only the supplier-version preview, not a separate source/translation form. Display all pages in a scrollable document view, preserving page boundaries and page order.
- Place editable note inputs directly over the rendered PDF, in the former price area, with one input per detected order line. The user should understand which note belongs to which item without consulting a separate list or side panel.
- A note field can show a subtle placeholder in the app (for example, `Tilføj note...`). Placeholder text, outlines, focus indicators, and other editor-only UI must never appear in the exported PDF.
- Notes should support ordinary text and line wrapping. Do not allow text to silently overlap another order line, footer, or page boundary. If a note does not fit its allocated area, show a clear warning, omit that note from the saved PDF, and still allow the user to save. Keep this simple; do not build a full word processor.
- Empty note fields produce no text in the exported PDF.
- Include a clear `Gem leverandør-PDF` action, a way to return to the import state, and a visible processing/error status. Avoid unnecessary controls.
- Keyboard navigation between note fields should follow the order of the order lines.
- The UI language should be Danish. The PDF's existing product descriptions remain unchanged in the MVP.

The most important interaction is editing notes directly in the PDF preview. Do not move note editing into a separate form or generic side panel.

## 4. PDF output and sensitive information

The output must remain a normal `.pdf` file that opens in standard PDF readers and can be attached to an email.

For the MVP, an **image-based / flattened PDF is acceptable and preferred**. Text in the output does not need to be selectable or searchable. Use this to make the removal process straightforward and robust:

1. Render each original PDF page to a sufficiently high-resolution image (target 300 DPI by default, or another justified setting that keeps small text legible when viewed and printed).
2. Apply opaque masks to all financial areas that must be removed.
3. Draw the user's notes into the cleared note areas.
4. Create a brand-new PDF from the processed page images.

Never merely draw a white rectangle over the original PDF while retaining its original text objects underneath. Never copy original page objects, text layers, annotations, attachments, form fields, optional-content layers, or metadata into the output. The new PDF should be built only from the final processed page images. Verify that extracting text from the exported PDF does not reveal the original source text or prices.

### Areas to remove

The two supplied anonymized sample PDFs use this color convention (the user changed the colors compared with earlier screenshots):

- **Red markings = areas the application must remove.** This includes the complete financial price area on the right side of the line-item table, including the `Enhedspris` and `Beløb` headers and all values beneath them. It also includes the financial summary/totals area at the bottom of the document, including labels and values such as `Valuta`, subtotal, discount, fees, net amount, VAT, rounding, and `I alt`. Treat the marked right-hand price area as one continuous region on each relevant page.
- **Blue markings = information the user manually anonymized for privacy in the sample files.** These blue areas are not instructions for the application to remove. They may cover company/contact details, addresses, order/customer identifiers, item numbers, compliance/instruction/EAN values, or other sensitive values. Do not infer processing rules from the blue masks. In actual documents, preserve required non-financial line-item information, including line number, item number, description, delivery date, quantity (`Antal`), and unit (`Enhed`).

The note inputs go in the cleared right-hand price area and are associated with individual order lines. Do not add notes inside the existing `Beskrivelse` text in the MVP.

The financial regions must be removed on every page where they occur, including continuation pages and the final page. Do not assume the PDF has one page. The order and return-order quantities/signs must be preserved exactly as printed; for example, do not change negative quantities to positive quantities.

### Fail-safe behaviour

This application is used to remove financial information. The user has chosen to allow saving even when analysis is uncertain, with a clear warning and conservative fallback masks.

- If the application cannot reliably identify the expected document layout, price area, totals area, or order-line positions, it must explain what could not be verified and keep Save available.
- For an uncertain layout on supported page geometry, mask the broad right-hand financial area starting at the table header and the lower financial-summary area. Preserve the document header above the table. Allow notes only when the line slots and cleared price area are still verified and the notes do not overlap the totals mask; otherwise omit notes. If the page geometry or financial-column position cannot be verified, mask the entire page. Keep the warning in the app UI; do not stamp it into the supplier PDF.
- Never silently skip an order line or financial region. Keep uncertainty visible in the app so the user can inspect the resulting PDF and decide whether to use it.
- If page dimensions, rotation, crop box, or layout differ unexpectedly, detect and report the difference; use the full-page fallback mask when geometry is unsupported.
- Preserve the original PDF untouched.
- Do not log extracted customer text, names, addresses, prices, or notes. Logs may contain technical status, page numbers, and counts only.
- Process documents locally. Do not send PDF content to external services or AI APIs.

## 5. Product descriptions and future translation

Some text under the existing `Beskrivelse` column is currently Danish. The user sometimes manually adds or substitutes English information in the old price area. The user may later want common Danish descriptions translated using a small local phrase dictionary.

For the MVP:

- Preserve the original `Beskrivelse` text exactly as it appears.
- Implement per-order-line supplier notes in the cleared price area. This is the priority.
- Do not integrate a translation API, LLM, or other external translation service.
- Do not spend time implementing the translation dictionary yet. Keep the code reasonably easy to extend with a local dictionary in a later phase, but do not create speculative abstractions now.

## 6. Technical choices

- Language: C#.
- UI: WPF / XAML.
- Target framework: `net10.0-windows` (Windows desktop application). Prefer .NET 10 LTS for this project rather than changing to a newer short-term release without a concrete reason.
- Editor: Visual Studio Code with the C# Dev Kit / .NET SDK. Visual Studio is not required.
- The app is local-first and Windows-only.
- Use nullable reference types and implicit usings.
- Prefer a small MVVM structure using built-in WPF features. Do not add a large MVVM framework, dependency-injection framework, database, or other infrastructure without a clear need.

### Proposed PDF library direction

Start by evaluating this lightweight, local-processing stack:

- **UglyToad.PdfPig** for extracting selectable text, words, and their positions from the source PDF.
- **PDFtoImage / PDFium** for rendering source PDF pages to images.
- **SkiaSharp** for masking image regions, drawing notes, and creating the new image-based PDF.

Before adding packages, verify current stable versions, compatibility with the chosen target framework and Windows architecture, native runtime requirements, maintenance status, and licence terms. Use stable packages only. Prefer permissive open-source licences. Do not introduce a commercial, paid, or AGPL-only dependency without first explaining the trade-off and obtaining the user's approval. Do not assume these exact libraries are mandatory if a better maintained, compatible, permissively licensed option is identified; explain any material change.

Do not add OCR in the MVP: the user's source PDFs have selectable text. If a supplied sample unexpectedly has no usable text layer, report that rather than silently introducing OCR.

## 7. Suggested solution structure

Keep the codebase small but separate UI concerns from PDF processing so the processing logic can be tested independently. A reasonable starting structure is:

```text
SupplierPdfConverter/
├── AGENTS.md
├── SupplierPdfConverter.sln
├── src/
│   ├── SupplierPdfConverter.App/       # WPF window, views, view models, UI state
│   └── SupplierPdfConverter.Core/      # document models, layout analysis, PDF pipeline
├── tests/
│   └── SupplierPdfConverter.Tests/     # unit and processing tests
├── samples/
│   ├── input/                          # local sample PDFs; do not commit
│   └── output/                         # local generated PDFs; do not commit
└── .gitignore
```

This is a suggestion, not a reason to create unnecessary layers. Use a few clear classes with single responsibilities. Do not create an interface for every class or add abstractions for features that are not in the MVP.

Possible core models include `SourceDocument`, `DocumentPage`, `OrderLine`, `LineNote`, and a single shared `DocumentLayoutProfile`. Keep the actual names and design sensible as implementation evolves.

Centralize all coordinate conversion. PDF coordinates, rendered-image pixels, and WPF device-independent units are different coordinate spaces. Do not scatter conversion formulas across UI and processing code. Correctly account for page dimensions, crop boxes, and page rotation.

## 8. Layout analysis — use the supplied samples and a privacy-preserving local diagnostic

The user has supplied two visual reference PDFs and does not want to create more samples:

- `Sample1_redacted(1).pdf`: one-page purchase order with one visible order line.
- `Sample2_redacted.pdf`: three-page return order with multiple order lines and continuation pages.

These sample PDFs are visibly anonymized using **blue** masks and marked for application removal using **red** masks. The files are rasterized/image-based: text extraction from them returns no usable text layer. This is expected because the anonymization tool flattened the pages. Do not mistake this for the format of the user's real incoming documents; the user has confirmed that the original PDFs received by email contain selectable text.

Use the supplied PDFs as visual references for page layout, page order, line spacing, the red removal zones, and the intended blue privacy masks. Do not require the user to create more samples. Do not try to recover or infer the content hidden by blue masks. Do not use OCR as a workaround for the missing text layer in these reference PDFs.

Because the visual samples do not contain selectable text, do not claim that text extraction or exact PDF text coordinates have been verified from them. Instead, implement a privacy-preserving local diagnostic step for the user's real PDFs: it should inspect the PDF locally and report only non-sensitive structural information needed for layout configuration, such as page dimensions, rotation, crop box, recognized fixed header labels from a small explicit whitelist, and the bounding boxes/counts of likely line items and financial columns. Avoid logging or sending customer names, addresses, order numbers, product descriptions, prices, or other free text. The user can run this diagnostic locally and review the result before sharing any output. If exact coordinates cannot be safely established from the references plus local diagnostics, ask the user to verify them locally rather than guessing.

Create `samples/input/` and make local sample files ignored by Git. Use the two supplied visual references if the user places them there. Do not ask the user to create additional anonymized PDFs. The user may optionally run the app on their original PDFs locally for verification, but do not require uploading or sharing unredacted PDFs with the AI agent.

Use the available evidence to:

- Inspect page sizes, page rotation, crop boxes, text words, and coordinates.
- Identify shared table headers and their positions.
- Identify the price/amount columns and the bottom financial summary.
- Determine how order lines are represented and grouped, including multi-line descriptions and sub-lines such as compliance, instruction, or EAN information.
- Determine how continuation pages work. Some pages may continue line numbering without repeating all headers; do not assume every page repeats the first-page header.
- Determine the vertical bounds of each order line so that its note field can be positioned without overlapping another line.
- Confirm that the same layout profile works for both purchase and return orders and for documents with multiple pages.

Write the findings and any verified layout assumptions to `docs/layout-analysis.md`. Keep document-specific coordinates and layout rules in one centralized configuration/profile, not scattered through the code.

If the original PDFs are not yet present, do not invent coordinates or claim that PDF processing is complete. You may build the solution skeleton and UI first, but clearly mark the document-processing stage as waiting for samples.

## 9. Implementation phases

Work through these phases in order. Build and test after each meaningful phase. Do not implement future features early.

### Phase 0 — Inspect and plan

- Inspect the repository and existing files before creating or replacing anything.
- Check the installed .NET SDK (`dotnet --info` and `dotnet --list-sdks`).
- Confirm that the Windows WPF workload/targeting packs required for `net10.0-windows` are available.
- Check whether the two supplied visual reference PDFs exist in `samples/input/`. They may be image-only and are intended for visual layout reference, not text extraction.
- Summarize the current state and any real blockers. Do not assume the workspace is empty. Do not ask the user to create more sample PDFs.

### Phase 1 — Minimal application skeleton and UI

- Create the solution and the small App/Core/Tests structure if needed.
- Create a Danish WPF import view with drag-and-drop and a browse button.
- Create the document editing view: scrollable rendered-page area, with support for note input controls over a page image, and a save action.
- Add basic error and busy states.
- Ensure the app builds and opens. Do not fake successful PDF conversion if the processing pipeline is not implemented.

### Phase 2 — Inspect samples and implement layout analysis

- Use the two supplied red/blue-marked PDFs to establish the visual layout profile. Remember: red = application removal target; blue = user-applied privacy anonymization only.
- Since the supplied references are rasterized and have no usable text layer, implement and validate text extraction against a synthetic text-based PDF fixture with fictitious data, then add a privacy-preserving local diagnostic for the user's real selectable-text PDFs. Do not request further samples or unredacted customer PDFs.
- Implement reliable extraction of order lines and relevant page regions.
- Support multi-page documents and continuation pages.
- Verify the same profile against both purchase orders and return orders.
- Add tests for text extraction, line grouping, page transitions, and coordinate mapping where practical.
- If the actual samples show that one shared profile is not sufficient, stop and explain the evidence before introducing a second profile.

### Phase 3 — Safe PDF transformation

- Render every source page at the chosen output resolution.
- Mask the price/amount area and financial totals with opaque pixels.
- Keep all required product and quantity information visible.
- Generate a new image-based PDF from the processed pages only.
- Strip source metadata and do not carry over any original PDF objects.
- Re-open the generated PDF and validate page count, dimensions, and that no source text remains extractable.
- If any financial area or page was not confidently processed, allow the user to save with fallback masks and a visible in-app warning; keep note fields enabled when their placement is independently verified, and omit note text only when placement is uncertain. Keep the exported supplier PDF free of warning banners.

### Phase 4 — Inline per-line notes

- Overlay one editable note field in the cleared price area for each detected order line.
- Keep each note tied to its line model, not just to a page coordinate.
- Keep fields correctly aligned when pages are resized or displayed at a different zoom.
- Support wrapping; if a note overflows, omit it from the PDF, show a warning, and keep Save available.
- Draw only actual note text into the exported page image. Do not export placeholders, borders, or other editor UI.
- Verify that notes appear on the correct page and next to the correct order line.

### Phase 5 — End-to-end verification and usability

- Test a multi-page purchase order and a multi-page return order.
- Check that all expected financial areas are removed on all pages.
- Check that item numbers, descriptions, delivery dates, quantities, units, and negative quantity signs are preserved visually.
- Check that blank notes remain blank and populated notes appear in the right line.
- Check long notes, page navigation/scrolling, save path, output filename, and opening the generated PDF in a standard PDF reader.
- Confirm that the original file is unchanged.
- Update the README with setup, build, run, and usage instructions.

## 10. Acceptance criteria for the MVP

The MVP is complete only when all of the following are true:

1. The user can drop or browse for a source PDF.
2. Both purchase orders and return orders are handled by the same layout profile.
3. Documents with multiple pages are handled; page count and page order are preserved.
4. Price/amount columns and the bottom financial totals are removed from every relevant page.
5. Item number, description, delivery date, quantity, unit, and line numbering remain readable and in the right order.
6. The app displays the supplier version and allows a note to be entered directly in the cleared price area for each order line.
7. Notes are correctly associated with their order lines and appear in the exported PDF; empty notes do not appear.
8. The result is a normal `.pdf` file, even though its page contents are flattened images.
9. The output contains no extractable original text, price text, hidden original PDF content, or original metadata.
10. The app warns when it cannot verify the layout or redaction areas, applies broad or full-page fallback masks, and still allows the user to save.
11. The source PDF remains unchanged and processing happens locally.

## 11. Scope exclusions for the MVP

Do not implement these unless the user asks later:

- Automatic translation of the original Danish `Beskrivelse` text.
- A phrase dictionary for recurring Danish descriptions.
- AI/LLM integration or external translation APIs.
- Automatic emailing or Outlook integration.
- Editing arbitrary PDF text, moving document elements, or a general-purpose PDF editor.
- Multiple customer templates or a template designer.
- Database, server, cloud storage, user accounts, telemetry, or licensing system.

## 12. Working agreements for Codex

- Work in small, reviewable increments. Explain what you will do before a non-trivial implementation step, then execute it.
- Prefer the simplest implementation that meets the requirements.
- Do not replace working code or files without inspecting them first.
- Do not guess document coordinates or silently omit uncertain content to make a demo pass. The explicit user-approved fallback masks and note omission must remain accompanied by an in-app warning.
- Never use real customer data in committed fixtures, screenshots, logs, or documentation. Keep local PDFs in ignored sample folders.
- Do not send document content to external services.
- Verify package licences and avoid adding unnecessary dependencies.
- Run `dotnet build` and relevant tests after changes. Fix errors caused by the changes before proceeding.
- Keep the README and layout-analysis document accurate as implementation evolves.
- At the end of each phase, report: files changed, what works, build/test results, remaining risks, and the next step.
- If a requirement cannot be implemented safely from the available sample data, stop and ask one specific question rather than inventing a rule.
