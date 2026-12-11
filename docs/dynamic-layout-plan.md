# Plan: make layout handling more dynamic

## Recommendation

Proceed in small stages. The app should adapt to measured variation within the known order format. If it cannot verify a precise redaction, it should warn in the app, apply conservative fallback masks, omit uncertain notes, and still let the user save. It should not infer arbitrary customer templates or guess at missing content.

The failed order is a useful example: its four lines and totals were on page 1, followed by a page containing only the repeated footer and page number. The app initially assumed totals belonged on the last page. That page-flow assumption has since been relaxed using a verified footer-only-page candidate. The earlier redacted copy had no text layer, so visual structure can guide review but cannot establish text coordinates.

## Current constraints

- The layout profile expects A4 portrait pages with exact media and crop boxes.
- Header labels are checked against narrow, fixed PDF-point positions.
- Line anchors are detected when a delivery-date token and numeric quantity align in fixed column bands. EAN and Varenummer values are not line anchors.
- Financial columns are recognized from fixed header positions. Continuation pages inherit the first page's columns when page geometry matches.
- Summary labels are recognized by a whitelist and fixed horizontal positions.
- The plan builder now masks a fully recognized totals table wherever it occurs and allows a final page only when it is a verified repeated-footer-only page.
- Note fields currently use a fixed height and width; placement is based on detected line-group bounds.

These rules work for the reviewed documents, but position and page-box changes can still cause safe documents to be rejected. Broader recognition must be backed by structural evidence before it affects export.

## Design principles

1. **Keep one shared order format.** Purchase and return orders continue through the same pipeline. Support differences through detected page and row structure, not separate templates without evidence.
2. **Use semantic anchors plus geometry.** Recognized labels locate columns; several aligned row clues identify order lines. Distances and numbering sequence can support a decision but must not be the only evidence.
3. **Treat EAN and item numbers as optional content.** They can be absent, repeated, or anonymized. Do not require them to find an order line.
4. **Adapt only inside validated bounds.** Normalize supported page coordinates and infer columns from headers, but reject ambiguous headers, overlapping regions, unexplained rows, and unsupported rotations or page boxes.
5. **Keep diagnostics private.** Reports may include page numbers, whitelisted labels, counts, classifications, and bounding boxes. Never include arbitrary document words, identifiers, amounts, notes, metadata, or source paths.
6. **Keep output image-only and make uncertainty visible.** Every page is rendered and transformed into a new image-only PDF. If precise redaction or note placement is uncertain, use the conservative fallback, warn in the app, and let the user decide whether to use the result.
7. **No OCR or external processing.** The expected incoming PDFs have selectable text and processing remains local.

## Implementation roadmap

### Stage 1 — Establish a structural baseline

Extend the local diagnostic before changing export decisions. For each page, report text-free geometry for:

- detected table-header labels and their relative positions;
- candidate line-number cells, date cells, quantity cells, and unit cells;
- row groups and unassigned rows;
- recognized financial-header and totals-label groups;
- repeated footer rows, page-number candidates, and unexplained text rows;
- page classification candidates such as order-content, totals, continuation, or footer-only.

Use page-relative coordinates alongside PDF points so differences in scale, crop, and translation are visible. Include a short reason for each classification, not a document-text excerpt. Keep report schema versions explicit and do not overwrite existing reports.

**Gate:** Run the diagnostic locally on the already-tested purchase and return documents and on the failed order's original. Confirm that the report exposes enough structure to explain each page while containing no free text or sensitive values. Do not change export behavior in this stage.

### Stage 2 — Replace exact page coordinates with a bounded geometry model

Recognize the page box and orientation, then normalize coordinates to page width and height. Detect the table header row using the known label set and their left-to-right order. Derive each column band from the detected header bounds and neighboring column centers rather than requiring exact x coordinates from one sample.

Retain validation for label order, minimum separation, plausible column widths, page bounds, and supported page orientation. Continue to reject unexpected crop boxes or rotations until a corresponding coordinate transform is implemented and reviewed. Keep all transformations centralized in the layout profile/coordinate mapper.

**Gate:** Existing supported reports must map to effectively identical column bands and masks. A shifted or scaled synthetic fixture should be recognized only when the header evidence remains unambiguous. Ambiguous headers reject the precise mask plan and invoke the user-review fallback.

### Stage 3 — Make order-line detection resilient to optional fields and variable spacing

Use the detected column bands to find candidate row anchors. Prefer a line-number cell in the line-number column when present; corroborate it with one or more of delivery date, quantity, and unit in their respective columns. Do not require a specific item number, product description phrase, EAN, or fixed vertical gap.

Treat line numbering as supporting evidence: numbering can skip, repeat, or continue across pages. Detect candidates from aligned cell positions and reject rows that are ambiguous or conflict with another anchor. Group wrapped descriptions and sub-lines up to the next confidently detected anchor or a verified page boundary. Keep trailing rows and cross-page continuations unresolved unless the next-page evidence supports the association.

**Gate:** Verify ordinary rows, optional/missing EAN, repeated Varenummer, different row heights, wrapped descriptions, negative quantities, and a line continuing across a page. Report candidate counts and bounds only. Never silently omit a row.

### Stage 4 — Classify pages and locate financial regions wherever they occur

Classify each page from its detected content, rather than assuming a fixed role from its page number. A page may contain order lines, a totals table, both, or only a verified repeated footer and page number. A footer-only page is acceptable only if all text is in the established footer band, the footer repeats across the document, and the page has no unexplained body content.

Find financial columns from their headers and verify their horizontal bounds on the page where the header appears. Inherit those columns on a continuation page only when page geometry and table structure are compatible. Find the totals area from the complete required label group and mask that page regardless of whether it is the last page. If a partial totals group or uncertain page classification prevents a precise mask, apply the fallback mask and show an in-app warning.

**Gate:** For every input page, the diagnostic must account for its text rows and identify whether a price-column mask and/or totals mask applies. Footer-only pages receive no financial mask only after their classification succeeds. Verify the plan covers every recognized financial label and values while preserving confirmed non-financial instructions and footer content.

### Stage 5 — Size note fields from verified line slots

Use the cleared price area and each verified order-line group to calculate note placement. Derive vertical space from neighboring line groups and page boundaries instead of assigning the same fixed height to every line. Keep each note tied to its line model and preserve keyboard order.

If the available slot is too small, overlaps another line, or approaches a footer/totals region, show a clear warning, omit uncertain note text, and keep Save available. Keep placeholders, focus styling, editor outlines, and warnings out of the PDF.

**Gate:** Check short and long lines, wrapped descriptions, variable line spacing, page continuation, long notes, and footer/totals proximity. Confirm that populated notes render next to the correct line and that empty notes remain absent.

### Stage 6 — Verify the adaptive pipeline and promote it carefully

Use synthetic text-based PDFs with fictitious content to exercise supported variations. Retain regression cases for the currently supported purchase and return layouts, multi-page lines, totals before a footer-only final page, and cases where the precise plan is rejected and fallback masks are selected. Compare the proposed mask plan with the rendered source locally; do not use real customer text in fixtures or commit local PDFs.

Before writing the output, validate page count and dimensions and verify that the generated image-only PDF has no extractable text. If classification or mask confidence is incomplete, use fallback masks and warn in the app. Preserve the source file unchanged.

**Acceptance:** Supported structural variations export with all financial content removed. Missing or conflicting anchors, partial totals, unclassified content, and unverified masks trigger conservative fallback masks and a clear in-app warning; Save remains available.

## Out of scope

- OCR, LLMs, external services, or uploading PDFs.
- Arbitrary template discovery or a customer template designer.
- Automatically accepting unknown header labels or unknown financial columns.
- Using fixed line spacing, item numbers, or EAN presence as the sole order-line signal.

## Recommended sequence

Implement Stage 1 first and review its local reports before changing the geometry or line-detection rules. Then take one stage at a time, keeping each change reviewable and retaining the fail-safe behavior. If a real document falls outside the verified bounds, add a diagnostic case and decide the smallest supported variation from that evidence.

## Execution status (2026-12-11)

The bounded layout recognition, structural diagnostics, line-anchor evidence, continuation review, user-review fallback masks, and note-slot sizing are implemented. Synthetic text PDFs cover baseline layout, single-page footer classification and line slots, bounded translation and scale, ambiguous-header rejection, fallback-mask selection, anchor evidence, and cross-page continuation. Schema 9 and schema 10 reports from the user's purchase, return, and failed-order documents established the current shared profile. Schema 10 exposed a single-page footer classification gap in the purchase order; schema 11 now recognizes the confirmed footer band and uses it to bound the final line even when there is no second page for comparison. The latest local check builds the solution and passes the synthetic checks.

The user runs the app on their selectable-text PDFs locally and supplies structural reports or observations. No private source PDF is required. The current export policy replaces the original plan's export-blocking language: uncertainty warns in the app, conservative masks are used, uncertain notes are omitted, and the user may still save. Warning UI is not part of the supplier PDF.

The user has now confirmed that the failed-order, purchase, return, and an additional purchase example all worked as intended in the app. Their four schema-11 reports all use the shared supported page/header profile and contain no ambiguous anchors or unsupported page classifications. The return report retains the expected page-2-to-page-3 continuation candidate; the failed-order report retains its verified footer-only final page.
