# Local PDF layout diagnostic

This command-line tool inspects a PDF on the user's computer. It writes a JSON report containing page count, page dimensions, rotation, crop/media boxes, counts of selectable text, exact matches for a short whitelist of fixed Danish labels, and candidate bounds for table headers and line rows.

The report does not include the source path, PDF metadata, customer details, product descriptions, prices, note text, or arbitrary extracted text. PDF words are read and matched in memory. Parser exception details are not printed because they can include paths or document content. The tool does not use OCR and does not create a supplier PDF.

Reported rectangles are axis-aligned bounds in PDF points (1 point is 1/72 inch), using the PDF coordinate origin at the lower-left. On rotated pages, text-position candidates are omitted. A line candidate starts at a row containing a date-pattern token in the delivery column and a numeric token in the quantity column. The report also includes table-text row bounds down to the next candidate anchor or a recognized financial-summary row. It supplies a vertical slot only when that lower boundary is found. These remain review candidates, not approved note or export bounds.

Build and run from the project directory:

```powershell
dotnet run --project tools/PdfLayoutDiagnostics -- "C:\path\to\source.pdf" "C:\path\to\layout-report.json"
```

Choose a new report filename; the tool refuses to overwrite an existing report. Review the JSON before sharing it. Its line boxes are diagnostic candidates only and must not be used as export coordinates until verified against the actual layout.

## Current report status and continuation pages

The diagnostic currently emits schema version 11. It reports page-relative bounds for recognized fixed labels, text-free row and cell candidates, anchor evidence, ambiguous anchor rows, unexplained rows, and page classification candidates with fixed reasons. Candidate cell roles (`line-number`, `date`, `quantity`, `unit`) are based on geometry and token shape only; their values are never written. Rows in the verified bottom footer band carry an `isFooterBandCandidate` flag, including when a one-page document offers no repeated-page comparison. A numeric token at the known lower-right page-number position is reported only as a boolean candidate. `unassignedTrailingTableRows` remains visible when a page-local footer boundary cannot be established. For pages with selectable text but no line anchors, `unanchoredTextRows` contains only each row's bounds and word count. Footer matching normalizes a lower-right numeric page token in memory; no row text or signature is serialized. These are diagnostic candidates, not export approval. Check `schemaVersion` before interpreting older reports.

Schema 11 recognizes only A4-like portrait pages within 3% width/height scale of the shared profile, with matching page-sized media/crop extents and zero rotation. It accepts a table-header transform only when all known headers appear in order, fit within a 3% horizontal scale, 1.5% translation, and 0.5% page-width residual bound. Relative bounds are fractions of page width and height with the PDF lower-left origin; point bounds remain available. Row classifications can overlap when a page contains both order content and totals. These bounds are recognition limits, not permission to infer a second template.

Run the current schema locally on the selectable-text originals using new output filenames:

```powershell
dotnet run --project tools/PdfLayoutDiagnostics -- "C:\path\to\purchase.pdf" "test_results/layouts/purchase-schema11.json"
dotnet run --project tools/PdfLayoutDiagnostics -- "C:\path\to\return.pdf" "test_results/layouts/return-schema11.json"
dotnet run --project tools/PdfLayoutDiagnostics -- "C:\path\to\failed-order.pdf" "test_results/layouts/failed-order-schema11.json"
```

The command refuses to overwrite an existing report. Review the report locally against the rendered pages before sharing it; do not share the PDFs. The report contains layout candidates only, but the user should confirm that before sharing any output.

Run the privacy-safe synthetic regression checks with fictitious text:

```powershell
dotnet run --project tools/PdfLayoutDiagnostics -- --self-test-layout
```

The self-test creates temporary local PDFs and checks baseline, single-page footer classification, bounded translation/scale, ambiguous-header rejection, anchor evidence, cross-page continuation, and warning-mode fallback masks. It writes no fixtures or source text into the repository.

Continuation pages have no financial totals, as confirmed by the user. A last line can receive a page-local slot when the confirmed footer band verifies the end of body content, including on a one-page order. Possible continuation rows on the following page remain separately reported and are not silently merged. If neither a totals boundary nor a footer-band boundary verifies the slot, the note position remains uncertain; the app shows a warning and uses fallback masks.

Rerun the tool locally on the original documents using new output names, for example:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' run --project tools/PdfLayoutDiagnostics -- 'C:\path\to\purchase.pdf' 'test_results/layouts/purchase-layout-v6.json'
& 'C:\Program Files\dotnet\dotnet.exe' run --project tools/PdfLayoutDiagnostics -- 'C:\path\to\return.pdf' 'test_results/layouts/return-layout-v6.json'
```

The JSON is structural only; inspect it locally before sharing. Do not share source PDFs. New trailing-row candidates require local visual interpretation before any line bound is approved.

## Review of schema-3 reports

The reviewed local reports are `purchase-layout-v3.json` and `return-layout-v3.json`. Both are schema 3 and found selectable text on all pages. The purchase report has one page/one line candidate. Return candidate counts are 5, 9, and 6 on pages 1ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â‚¬Å¡Ã‚Â¬ÃƒÂ¢Ã¢â€šÂ¬Ã…â€œ3.

The final line candidate on return page 1 has no lower boundary or slot and reports 7 unassigned trailing table-text rows. Page 2 likewise has no boundary or slot and reports 4 such rows. These may include footer/table content and are not automatically part of the final order line. The final candidate on page 3 has a financial-summary boundary and candidate slot, but this alone does not approve the whole slot for notes. See `docs/layout-analysis.md` for the recorded interpretation.

No page-edge boundary is assumed. The continuation-page final-line bound remains unresolved; redaction/export coordinates are not approved. Local visual interpretation established that page 1 ends with order 5's EAN row, while order 14 starts on page 2 and continues on page 3. No original documents need to be shared. Exact PDF-point line bounds still need implementation and verification.

The user has confirmed a 161-character company-information footer and a page number on every page, plus two preserved instruction lines before the totals row (`BekrÃƒÆ’Ã†â€™Ãƒâ€šÃ‚Â¦ft venligst ordren pÃƒÆ’Ã†â€™Ãƒâ€šÃ‚Â¥ mail:[mail]`; `Fakturering bedes tilsendt: [mail]`). This explains why trailing page text is not necessarily part of a final line. Do not log or document actual email values. The footer and page number must be excluded from line grouping; the two instruction lines are not financial totals and should remain visible. Exact association of each reported trailing row still needs local visual confirmation before using a line boundary or mask.

The current diagnostic emits schema version 4. It adds a warning when a page's final line candidate has no verified lower boundary: the candidate may continue on another page or be followed by non-line content. This matches the confirmed order 14 continuation and footer scenario, while keeping the result unresolved. The warning does not create a line bound or authorize export. Existing v3 reports remain valid historical reports; rerun locally to receive the new warning.

Schema 4 also reports `repeatedBottomRowCandidates`: rows in the lowest 15% of pages whose normalized text signature matches on at least two pages. Matching text is compared only in memory and is never written to JSON; output contains row bounds and the matching-page count only. This is a conservative structural hint for locating repeated footer material, not proof that a row is footer text and not a masking or order-line boundary. A user must compare the candidate bounds with the local page view before any layout rule uses them.

## Schema-4 report review

The new local reports are schema 4. The return report contains a bottom-row candidate repeated on all three pages at approximately (122.7, 17.4, 472.7, 23.8) points. This is consistent with the confirmed company footer, but it does not bound the full 161-character footer or include the separate page number. Two other repeated-row candidates appear on only two pages; treat them as unrelated review candidates. The tool does not use any of these as a line boundary or redaction rule.

The last candidates on return pages 1 and 2 still have no verified lower boundary, no note slot, and 7/4 trailing table-text rows. The new warning makes this explicit. The page-3 final candidate has a financial-summary boundary. These findings do not establish order 14's cross-page association or authorize export.

## Schema-5 cross-page review output

Schema 5 adds `crossPageContinuationReviews`. When a page ends with an unbounded line candidate, this pairs its trailing-row bounds with table-text rows before the first line anchor on the next compatible page. These are geometry-only candidates; the tool does not claim that they belong to the same order. No source text is emitted, and no line/note/export bounds are inferred. Run the diagnostic locally with new `purchase-layout-v6.json` and `return-layout-v6.json` output paths to inspect this field. Do not overwrite the v4 reports.

## Schema-5 reports reviewed

The new purchase and return reports are schema 5. Return page 1's final candidate has seven trailing rows, while page 2 has no leading rows before its first anchor; this is consistent with order 5 ending on page 1 and a new order starting on page 2. Page 2's final candidate has four trailing rows, and page 3 has three leading rows before its first anchor, consistent with order 14 continuing onto page 3. These counts and bounds do not themselves prove the row text or line association; the user's local visual description supplies that interpretation.

The final candidates on return pages 1 and 2 remain unbounded and have no note slot. The repeated bottom row at approximately (122.7, 17.4, 472.7, 23.8) points is consistent with the company footer, but the complete footer/page-number region and exact line-to-footer boundary are not established. Export remains disabled pending verified masks and line bounds.

Schema 6 adds `hasPossibleContinuationRows` to each `crossPageContinuationReviews` entry. It is true when the next page has table-text rows before its first detected line anchor. This is a review flag, not proof that they continue the same order. For the reviewed return layout, the v5 evidence means page 2 to page 3 is flagged and page 1 to page 2 is not. No rows are merged and no note/export bounds are produced.

## Schema-6 report review

The new reports declare schema 6. The return report marks page 1 → 2 as `hasPossibleContinuationRows=false` (7 trailing, 0 leading rows), consistent with a new order on page 2. It marks page 2 → 3 as true (4 trailing, 3 leading rows), consistent with order 14 continuing on page 3. This validates the flag against the user's visual description, but the flag alone does not establish row identity. The page 2 final line remains without a verified lower boundary or note slot; export remains unapproved.

The diagnostic recognizes the two confirmed instruction phrases before totals and reports only their fixed labels and bounds. Email values are not included. They are non-financial content to preserve, not part of the totals mask.

## Instruction phrase verification from v7 reports

The new reports (`purchase-layout-v7.json`, `return-layout-v7.json`, schema 6) recognize both instruction phrases on the purchase page and return page 3. No email values are included. Both phrases are above the eight totals labels: purchase instruction rows at y≈381/358 pt and totals at y≈316 pt; return page 3 instructions at y≈199/176 pt and totals at y≈135 pt. Return pages 1–2 have no instructions or totals. The phrases are confirmed preserved content and must stay outside the totals redaction. These coordinates are review evidence, not mask coordinates.
