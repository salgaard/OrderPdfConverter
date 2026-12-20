# Layout analysis

## Evidence inspected

The available PDFs are privacy-anonymized visual references in `samples/`:

| Reference | Visual type | Pages | Page geometry |
| --- | --- | ---: | --- |
| `Sample1_redacted.pdf` | Purchase order | 1 | A4 portrait, 595.44 × 841.68 pt, rotation 0 |
| `Sample1_redacted2.pdf` | Purchase order with financial labels visible | 1 | A4 portrait, 595.44 × 841.68 pt, rotation 0 |
| `Sample2_redacted.pdf` | Return order | 3 | A4 portrait, 595.44 × 841.68 pt, rotation 0 |

Every reference page has matching media and crop boxes from `(0, 0)` to `(595.44, 841.68)` pt. `Sample1_redacted2.pdf` visibly preserves the financial header and summary labels, but rendered text extraction yielded no usable text. The references are flattened images, as expected from the anonymization step, so no selectable text boxes, line grouping, or source text coordinates can be verified from them.

## Visual observations

- The purchase-order reference shows one visible order line. Its non-financial row contains a line number, anonymized item number, description, delivery date, quantity, and unit. Several compliance, instruction, and EAN sub-lines appear under that product description.
- The return-order reference spans three pages and shows multiple order lines. Line numbering continues onto pages 2 and 3. Those continuation pages do not repeat the full first-page header.
- Red masks mark the right-side price area and the financial summary area. `Sample1_redacted2.pdf` makes the column labels `Enhedspris` and `Beløb` visible. It also shows the totals labels `Valuta`, `Subtotalbeløb for salg`, `Slutrabat`, `Gebyrer`, `Nettobeløb`, `Moms`, `Afrunding`, and `I alt`. The project brief requires those labels to be included in removal areas even when they are not covered by the red rectangles in this added reference. The right-hand red mask covers the price/amount values for the visible item row; a separate red mask covers summary values. The return-order references show the financial column marked on each page and a wide totals mask on the final page.
- Blue masks are user anonymization only. They cover identifying fields and parts of item information in the references. They are not additional application redaction rules.
- The visible return quantities include negative signs. The application must preserve printed signs exactly.
- At 120 DPI, the red-filled interior of the financial masks measures approximately as follows in PDF points (origin at lower-left; black outline excluded). These values were measured from the rasterized reference images and document only the marked examples; mask extents vary by page and are not themselves a universal production rule.

| Reference page | Red area | Approximate bounds (left, bottom, right, top) pt |
| --- | --- | --- |
| Purchase, `Sample1_redacted2.pdf` | Price values | (446.73, 487.13, 591.24, 508.13) |
| Purchase, `Sample1_redacted2.pdf` | Totals values | (10.79, 289.16, 588.24, 307.16) |
| Return, page 1 | Price column | (447.33, 122.98, 592.44, 523.73) |
| Return, page 2 | Price column | (458.72, 85.79, 590.04, 832.68) |
| Return, page 3 | Price column | (462.92, 167.98, 590.04, 833.88) |
| Return, page 3 | Totals values | (9.59, 106.18, 588.84, 141.58) |

The visible table and labels in `Sample1_redacted2.pdf` are useful visual evidence even though the PDF is image-only. The project brief requires including the financial headers and summary labels in the masks; those labels sit just above the red-filled value areas in the purchase reference.

## Current layout conclusion

The visual references and the two local structural reports support one shared layout profile for both document types: matching A4 page geometry, header labels at matching positions, financial columns on the right, and line continuation across pages. The reports confirm header positions and line-anchor candidates, but they do not establish full vertical bounds for wrapped descriptions and sub-lines or complete redaction rectangles. No production mask or note-field coordinates have been approved. Export must remain disabled until all financial areas and complete line groups are verified.

## Text-based diagnostic reports reviewed

The user ran the local diagnostic on one original purchase order and one original return order. Only the resulting structural reports were inspected; the PDFs were not shared.

- Both reports contain selectable text on every page. All four pages are A4 portrait at 595.44 × 841.68 pt, rotation 0, with media and crop boxes `(0, 0, 595.44, 841.68)`.
- The purchase order has one line-anchor candidate. The return order has five, nine, and six candidates on pages 1–3. These counts match the visible line counts in the anonymized references.
- The purchase and return documents report the same table-header bounds. In PDF points from the lower-left origin, the detected labels are: `Beskrivelse` x=127.99–169.44, `Levering` x=285.18–316.38, `Antal` x=349.79–369.59, `Enhed` x=373.62–396.73, `Enhedspris` x=449.77–490.06, and `Beløb` x=571.31–592.54. The header row is approximately y=518.48–524.52.
- The return-order continuation pages have no repeated table or financial headers. The diagnostic inherited the shared table-column reference from page 1 because all page boxes and dimensions match.
- Financial-summary labels appear on the purchase page and return page 3, not on return pages 1–2. Their vertical positions differ by page, so totals must be detected per page rather than masked at one fixed y-coordinate.
- Anchor rows identify the delivery-date and quantity row. Their reported bounds cover the description-through-unit part of that baseline; they do not include the line-number and item-number columns and do not yet include wrapped descriptions or sub-lines. They are useful anchors, not complete order-line rectangles.

The initial reports missed three labels visible in `Sample1_redacted2.pdf`. The updated reports now recognize all eight totals labels: `Valuta`, `Subtotalbeløb for salg`, `Slutrabat`, `Gebyrer`, `Nettobeløb`, `Moms`, `Afrunding`, and `I alt`.

The updated associated-row report shows:

- The purchase line has eight table-text rows in its candidate group and a lower boundary at the totals row. The candidate vertical slot is about 184.8 pt high.
- Return pages 1 and 2 have line slots around 93 pt high between successive anchors. Their final line has no detected lower boundary, so the diagnostic correctly leaves that slot unset.
- Return page 3 has five slots around 93 pt and a final slot about 185.1 pt high, ending at the recognized totals row.

These are geometric candidates. In particular, text-row counts and a large vertical slot do not prove that all rows belong to one order line or that the whole slot is appropriate for a note. The continuation-page final line remains unresolved by text alone.

## Privacy-preserving local diagnostic

`tools/PdfLayoutDiagnostics` uses PdfPig locally to produce structural JSON for a user-selected source PDF. It reports page geometry, rotation and boxes, text/word counts, locations of exact matches from a small Danish fixed-label whitelist, and candidate order-line anchors where a delivery-date pattern and numeric quantity align with recognized table columns. On continuation pages with matching page geometry, it may reference financial-header and table-column positions detected on a previous page; the report marks the source page for inherited references. It never writes arbitrary source words, metadata, source paths, descriptions, identifiers, prices, or notes to the report or console. It does not use OCR.

Line positions and header bounds in the diagnostic are **candidates for review only**. A candidate anchor is a row containing a date-pattern token in the delivery column and a numeric token in the quantity column. The updated diagnostic also reports table-text row bounds between that anchor and the next line anchor or a recognized totals row, plus a vertical slot when it finds a lower boundary. A last line without a detected lower boundary has no slot. These row groups still need visual review, especially for wrapped descriptions and sub-lines, and must not be used directly for redaction or export. Continuation-page column inference is reported only when page geometry exactly matches a recognized prior table header.

## Package note

The Core project uses the stable `PdfPig` 0.1.16 NuGet package for local text and position extraction. It is Apache-2.0 licensed and targets .NET Standard, which is compatible with this project's .NET 10 target. It has no PDFium-style native runtime dependency. Rendering and flattened PDF generation packages have not been added or evaluated in this phase.

Verified page and header positions are centralized in `src/SupplierPdfConverter.Core/Layout/SharedDocumentLayoutProfile.cs`. The diagnostic checks page dimensions, rotation, media/crop boxes, and fixed-label positions against that profile. A mismatch prevents it from inferring line positions and adds a technical warning. The profile intentionally contains recognition bounds only; it does not yet contain a production redaction mask or note-placement rule.

## Remaining verification

- Regenerate the two diagnostic reports after the fixed-label whitelist update, then review the added totals-label positions. The reports can be reviewed before sharing; no source PDF upload is needed.
- Confirm whether the same text-layer table header labels and x-columns appear in both document types.
- Confirm how wrapped descriptions and sub-lines relate to each order-line anchor.
- Confirm that each page's price and amount columns and each relevant totals area are fully covered by verified regions, including continuation and final pages.
- Confirm page dimensions, rotation, and crop boxes from the actual documents before mapping PDF points to rendered pixels or WPF units.

## Current continuation-page boundary finding

The four existing layout reports (`purchase-layout*.json` and `return-layout*.json`) declare schema version 1. They predate the current schema-3 diagnostic, which now reports `UnassignedTrailingTableRows` below an unbounded final line. Treat the old reports as historical evidence only; their empty/missing trailing-row data cannot resolve the continuation-page boundary.

The user confirmed that continuation pages have no financial totals. The schema-3 diagnostic leaves the final line on a non-final continuation page without a lower boundary when it cannot identify one. It does not use the page edge as a substitute. Therefore the complete group and safe note height for that final line remain unverified. Do not approve line bounds, note slots, or export masks from the existing reports.

Next step: rerun locally against the same original purchase and return PDFs, saving new reports as `purchase-layout-v3.json` and `return-layout-v3.json` (the tool refuses to overwrite existing files). Review and share only those structural JSON reports. The trailing table rows still need visual interpretation on the user's computer; no more sample PDFs or original-document sharing is needed.

## Schema-3 report review (2026-12-10)

The newly supplied `purchase-layout-v3.json` and `return-layout-v3.json` both declare schema version 3 and contain selectable text on every page. The purchase report has one page and one line candidate; its final candidate is bounded by a recognized financial-summary row and has no unassigned trailing table rows. The return report has three pages with 5, 9, and 6 line candidates.

On return page 1, the final candidate has `NoLowerBoundaryDetected`, no candidate vertical slot, and 7 unassigned trailing table-text rows. On page 2, the corresponding values are no boundary, no slot, and 4 trailing rows. These rows are structural candidates only; they may include non-line table/footer content, so they cannot be assigned to that line by inference. The user confirmed these continuation pages have no totals. No page-edge boundary is used or justified. Thus final-line grouping and note height remain unresolved on both continuation pages.

On return page 3, the final candidate ends at a recognized financial-summary row, has a candidate vertical slot, and has no trailing rows. This establishes a geometric candidate boundary, not approval of the entire slot for note placement. The purchase and return documents share the observed page geometry and table columns, but the complete line grouping and price/amount redaction extents still need verification. Export remains unsafe until these are resolved.

The diagnostic report filenames and structural counts are recorded here; no document text or source path was copied into this analysis.

## User-confirmed footer and pre-total text

The user confirmed that every page has a company-information footer (161 characters) and a page number in the lower-right corner. This explains the presence of page-bottom text outside the order-line body; such text must not be assigned to the final order line. The user's documents also contain two instruction lines before the totals row: `Bekræft venligst ordren på mail:[mail]` and `Fakturering bedes tilsendt: [mail]`. These are non-financial content and should be preserved. The literal email values are intentionally not recorded here.

This confirmation classifies the existence and purpose of the footer and instruction text, but does not by itself establish the exact line-to-footer boundary or prove which individual reported trailing row belongs to which block. In particular, the schema-3 report has multiple trailing rows on return pages 1 and 2, including rows at different vertical positions. A local visual check is still needed to map the final order line's true last sub-line and the footer's first line. The page number and 161-character footer must be excluded from order-line grouping; the two pre-total instruction lines must be treated as content outside the totals mask unless the visual reference shows otherwise. Do not mask them or include them in a note slot by guesswork.

## User-confirmed order continuation (2026-12-10)

The user clarified the visible line flow in the return document:

- Page 1 ends with order 5. Its last line ends at an EAN sub-line, followed by a blank gap and the company footer.
- Page 2 ends midway through order 14. The last order content there is the description `Høvlet fire sider, justeret`, then the company footer.
- Page 3 resumes order 14 with a `Compliance:` sub-line.

This confirms that line content can span a page break. A page-local candidate extractor cannot treat the last anchor on page 2 as a complete line, and the next page's first content may be a continuation sub-line rather than a new order. The current report's counts (9 anchors on page 2, 6 on page 3) do not establish this association. A future grouping step must preserve order 14 across pages while excluding the page 2 footer and page number. Page 1's final EAN sub-line, by contrast, is the end of order 5 before the same footer. This visual description clarifies grouping but does not provide verified PDF-point bounds for note placement or masks.

The two instruction lines before the final totals remain non-financial content to preserve. The footer and page number repeat on all pages and are separate from the order body.

## Diagnostic schema 4 update

The diagnostic now emits schema version 4. In addition to leaving an unbounded final candidate without a slot, it adds a page warning that explicitly says the candidate may continue onto another page or be followed by non-line content. This reflects the confirmed order 14 page break and the repeated footer without pretending the tool can determine the correct grouping automatically. Existing v3 reports remain valid historical output; rerun locally if the new warning field is needed. The warning is informational and does not approve any note or export bounds.

Schema-4 reports additionally identify repeated bottom-row candidates. The diagnostic compares normalized row signatures internally for rows in the lowest 15% of each page and reports only bounds and the number of matching pages; source words are never serialized. This can help locate the repeated company footer. It remains a heuristic candidate: it must be visually checked locally and is not used as a line boundary, redaction mask, or export rule.

## Schema-4 report review (2026-12-10)

The user reran both local documents with the schema-4 diagnostic. `purchase-layout-v4.json` and `return-layout-v4.json` both declare schema 4. Purchase remains one page with one line candidate and a financial-summary boundary. Return has 5, 9, and 6 anchors on pages 1–3. The final candidates on pages 1 and 2 remain unbounded, have no slot, and report 7 and 4 trailing rows respectively; both pages now also carry the explicit unresolved-boundary warning. The page-3 final candidate has a totals-row boundary and no trailing rows.

The return report finds one matching bottom-row candidate on all three pages, with bounds approximately (122.7, 17.4, 472.7, 23.8) pt. This aligns with the user's confirmation of a repeated company footer, so it is a plausible footer row candidate. It is not a verified full-footer rectangle: the company footer is 161 characters, the page number is separate, and the report only matched repeated row signatures in the bottom 15% of pages. Two other repeated-row candidates occur on only two pages and are not classified as footer. No footer candidate is used as a line boundary or redaction mask.

These reports improve identification of repeated footer material but do not change the remaining safety finding: page 2's order 14 continues on page 3, and page-local anchors do not establish that association or a safe note area. Export remains unverified.

## Schema-5 cross-page review

The diagnostic now emits schema 5. For each page whose last line candidate has no lower boundary, `crossPageContinuationReviews` pairs that candidate's unassigned trailing-row bounds with table-text row bounds before the first line anchor on the immediately following compatible page. It also exposes those leading rows on the page record. This is a geometric review aid only: it does not assert that the rows belong to the same order or even to an order line. The user's confirmed order 14 continuation provides a local case to inspect, while footer rows and other page content remain possible. No text is included in this cross-page data, and no note or export bounds are created.

The schema-4 reports remain useful for the repeated footer candidate, but cannot contain the new cross-page pairing. Rerunning the local diagnostic into new `*-v5.json` files is needed to inspect this field; do not overwrite existing reports.

## Schema-5 report review (2026-12-10)

The new local reports `purchase-layout-v5.json` and `return-layout-v5.json` declare schema 5. The purchase report has one page, one candidate, and no cross-page review, as expected. The return report has two adjacent-page reviews:

- Page 1 candidate 5 has seven trailing row bounds; page 2 has no leading rows before its first anchor. This matches the user's description that page 1 ends at order 5's EAN row and page 2 starts a new order. The report alone does not classify the five intervening table rows; local visual confirmation supplies the EAN identification.
- Page 2 candidate 9 has four trailing row bounds; page 3 has three leading row bounds before its first line anchor. This aligns with the user's description that order 14 ends page 2 with its description and resumes page 3 with `Compliance:`. The diagnostic has surfaced the continuation rows, but it does not assign them to order 14 automatically.

The final candidates on pages 1 and 2 still have no verified lower boundary or note slot. The common bottom row (122.7, 17.4, 472.7, 23.8) pt is repeated on all three pages and is consistent with the known company footer. Additional footer text/page number and the exact boundary between line body and footer are not fully established by the report. The page-3 totals boundary remains recognized. No export bounds are approved.

## Schema-6 cross-page review status

Schema 6 adds `hasPossibleContinuationRows` to each adjacent-page review. It is true only when the following page has table-text rows before its first detected line anchor; it does not assert an order association. In the reviewed v5 return layout, this condition occurs for the page 2 to page 3 transition (three leading rows), but not page 1 to page 2 (zero leading rows). This distinction highlights the user-confirmed order 14 continuation for review while preserving the fail-safe behavior. The diagnostic still does not merge line groups or create a note slot.

## Schema-6 report review (2026-12-10)

The new local reports `purchase-layout-v6.json` and `return-layout-v6.json` declare schema 6. Purchase has no adjacent-page transitions. Return reports two reviews:

- Page 1 candidate 5 to page 2: 7 trailing rows, 0 leading rows, `hasPossibleContinuationRows=false`. This is consistent with the user's confirmation that order 5 ends on page 1 and a new order starts on page 2.
- Page 2 candidate 9 to page 3: 4 trailing rows, 3 leading rows, `hasPossibleContinuationRows=true`. This is consistent with order 14 continuing onto page 3, which begins with a Compliance sub-line.

This confirms the new status flag behaves consistently with the local visual description. It remains a candidate signal: it does not identify row text or prove association by itself. The user's observation provides the semantic association for this document. The final candidate on page 2 still has no line boundary or note slot, and no export mask/coordinates are approved.

## Preserved instruction phrase diagnostics

The local diagnostic now recognizes the two user-confirmed instruction phrases before totals: `Bekræft venligst ordren på mail` and `Fakturering bedes tilsendt`. Reports include only the fixed phrase labels and their bounding boxes; email values and all other free text remain excluded. These phrases are not financial-summary labels and must remain visible in any supplier output. Their recognized bounds are diagnostic evidence only and do not define a totals mask.

## Schema-6 instruction phrase report review (v7 filenames, 2026-12-10)

The local reports `purchase-layout-v7.json` and `return-layout-v7.json` use schema 6 and recognize both fixed instruction phrases without reporting email values. On the purchase page, `Bekræft venligst ordren på mail` is at y=381.0–387.2 pt and `Fakturering bedes tilsendt` at y=357.9–364.0 pt; the eight recognized totals labels share y=316.5–322.6 pt. On return page 3, the instruction phrases are at y=199.2–205.4 and y=176.2–182.2 pt; the totals labels are at y=134.7–140.8 pt. Since PDF y increases upward, both instruction lines are visibly above the totals row in these reports, leaving a gap. Pages 1–2 of the return document have neither instruction phrases nor totals labels, consistent with the final-page-only summary behavior.

This confirms the phrase recognition and their relationship to totals for the two reviewed documents. It does not define the complete totals mask or a universal coordinate rule. The instruction text must remain outside any financial redaction area.

## Dynamic-layout report review and implementation (2026-12-11)

Schema 9 reports from the user's selectable-text documents confirm one shared A4 portrait geometry and the same normalized table-header positions across the failed purchase, one-page purchase, and three-page return. The failed order has four page-1 line anchors and a repeated-footer-only page 2. The return has 5/9/6 anchors; page 2 to page 3 has four trailing and three leading structural rows, matching the previously confirmed line continuation. These reports contain structural fields only; source PDFs remain local.

Schema 10 implements bounded page/header recognition. It supports page width/height scale within 3% of the profile with matching page-sized media/crop extents and zero rotation. Header positions must fit a 3% horizontal scale, 1.5% translation, 0.5%-of-page residual, expected left-to-right order, and a bounded vertical band. Financial summary labels still require their verified positions. A synthetic text PDF accepted baseline, 5-point left-shifted, and 2%-scaled headers; a fixture with swapped header order was rejected.

Line anchors now use aligned date-plus-quantity cells, or a line-number cell corroborated by date, quantity, or unit evidence. Conflicting candidate cells are reported and make the strict mask plan unavailable. Repeated footer rows normalize only lower-right numeric tokens in memory to handle a changing page number. Unbounded final line groups can receive a page-local footer slot when that footer repeats on every page; adjacent-page leading rows remain exposed as continuation candidates.

Notes now use the detected financial-column bounds and each verified vertical slot. Slots under 18 points are treated as note-placement uncertainty. The strict plan validates unexplained rows against the table header, verified masks, continuation candidates, and footer/page-number evidence.

The user changed export policy: analysis uncertainty is a warning, not a save block. When the strict plan fails, the preview and export use broad fallback masks on supported page geometry, beginning the right financial strip at the table header and extending the lower mask through detected totals labels. The document header above the table stays visible. If line slots and the cleared price area remain verified, notes can still be entered; note fields that overlap the lower totals mask are disabled. The whole page is masked if geometry or the price column cannot be verified. The warning remains in the app UI and is not stamped into the supplier PDF. Long notes are omitted with an in-app warning instead of preventing the PDF from being saved. Fallback masks may hide unrelated order content.

## Raster pipeline and visual mask check

The project now uses PDFtoImage 6.0.0/PDFium for local 300-DPI rendering and SkiaSharp 4.159.0 for opaque masks and image-only PDF writing. The shared mask profile uses the verified financial header bounds, the repeated footer boundary, the page-specific line/table extent, and the recognized totals-label row. Continuation-page masks use the full right-hand strip shown by the red reference markings. The totals band includes all eight required summary labels and the measured values region while staying below the two recognized instruction phrases.

A local visual smoke check applied the report-derived masks to the anonymized purchase and three-page return references. It removed the red price strip, red border, and totals region while leaving blue privacy masks unchanged. The resulting three-page PDF reopened with the same page dimensions and no extractable text. These references validate rendering and mask geometry visually; the app still needs user-side verification on the original selectable-text documents. The mask plan is fail-closed when geometry, financial headers, totals labels, or preserved instruction phrases are missing.

The app now renders a masked preview with one 40-point note field centered on each detected line anchor. It rejects overlapping note fields and rejects export if rendered PDF page count, dimensions, or text-layer checks fail. Export is written to a temporary file and moved to the selected destination only after verification; choosing the source path is rejected.

## User test feedback and fixes

The first app test found three presentation issues: note fields sat at the date/quantity anchor instead of the full detected product-text group, editor text scaled down with the rendered page, and the XAML Danish strings had been double-encoded. The editor now centers each field on its detected row-group bounds, scales its text size with its 40-point field, and uses high-quality bitmap scaling. Rasterization/export resolution is now 450 DPI.

At that earlier point, the app presented a review-only image and disabled saving when redaction or note placement could not be verified. This behavior was superseded on 2026-12-11 by the user's instruction to always allow saving, warn in the app, and use conservative fallback masks.

## Failed order diagnostic review (2026-12-11)

The local schema-6 report for the failed two-page purchase order confirms that page 1 matches the current profile: it has four detected line anchors, a financial-column reference, and all eight required totals labels. Page 2 has selectable text (27 words) but no detected line anchors and no recognized totals labels. The user confirms page 2 contains only the repeated footer and page number. The redaction-plan builder currently requires at least one verified line on every page and the required totals on the final page, so export is blocked. The missing EAN marker is not a cause: line anchors are currently identified from delivery-date and numeric-quantity cells, not EAN or Varenummer.

Schema 7 adds `unanchoredTextRows` only on pages with selectable text and no detected line anchors. Each entry contains a text-free row bounding box and word count. The schema-7 report confirms that both page-2 text rows are below the footer boundary: one is the repeated footer row at y=17.4–23.8 pt, and the other is a bottom-right row at y=5.9–12.2 pt. Together with the user's confirmation that the page contains only the footer and page number, this explains why no line or totals were found.

Schema 8 adds `isFooterOnlyPageCandidate`. The candidate requires no line anchors, all text rows within the verified footer band, and a footer row repeated on every page. The redaction-plan builder permits this only on the final page and only when an earlier page has verified order lines and all required totals. That final page receives no financial mask and is preserved as rendered. Totals masks are placed on whichever page contains the fully verified totals labels, rather than assuming they occur on the PDF's final page. This exception is limited to the structurally verified footer-only case; a page with any text above the footer band still fails closed.

## Schema-10 report review and single-page footer fix (2026-12-11)

The user's schema-10 reports show the purchase page has the expected page geometry, all seven table headers, a financial-column reference, one corroborated line anchor, and the complete totals-label set. Its only uncovered rows are two rows at the bottom of the page (y=17.4–23.8 and y=5.9–12.2 points), matching the known company footer/page-number band. Because a one-page PDF has no second page for repetition comparison, schema 10 left those rows unexplained; the strict plan therefore selected broad fallback masks and omitted note fields.

Schema 11 marks rows inside the confirmed footer band directly from their position, including on one-page orders, and excludes those rows from unexplained body content. The same band can bound a final order-line slot when a one-page PDF has no next page to compare. Synthetic regressions confirm that the precise price/totals plan remains available with a single-page footer and that the final line receives a slot. The footer remains visible in the supplier output; removing it is optional and is not needed to verify the order content.

The user then confirmed successful app results for all four tested documents: the failed order, purchase, return, and an additional purchase example. Their schema-11 reports show the same A4 portrait geometry and shared header positions, recognized financial columns, no ambiguous anchors, and supported page classifications. The return remains 5/9/6 line anchors with a possible page-2-to-page-3 continuation; the failed order has four page-1 anchors and a supported footer-only page 2. The single-page purchase reports have one line anchor and all eight required totals labels. The app tests provide the local visual confirmation that the masks and note fields behave as intended on these examples.

## Totals-only final page (2026-12-20)

The schema-11 diagnostic for one tested purchase order reports four verified order lines on page 1 and all eight required financial-summary labels, but no order-line anchors, on page 2. The final page also has the repeated footer and page number. This is a supported document shape: the totals have flowed onto a separate page.

The strict redaction planner now accepts a no-line page when the complete whitelisted totals set is present. It applies the verified totals mask to that page and checks that every other structural row is either covered by the mask or belongs to the confirmed footer band. It does not create note fields on the totals-only page. Incomplete totals or unexplained page content still use the existing warned fallback behavior. The page-2 case no longer needs to be treated as a footer-only page.
