# OrderPDFConverter

Local Windows WPF application for preparing supplier copies of recurring purchase and return orders.

## Run

Requires the .NET 10 SDK and Windows desktop runtime.

```powershell
dotnet run --project src/SupplierPdfConverter.App
```

Run the command from the repository folder in PowerShell. It builds and opens the WPF app; use `Ctrl+C` in the terminal to stop it.

## Publish for Windows x64

After changing the app and wanting to refresh the distributable under `artifacts`, run these commands from the repository folder. They replace the publish folder and create a fresh ZIP for sharing:

```powershell
Remove-Item -Recurse -Force artifacts/OrderPDFConverter-win-x64 -ErrorAction SilentlyContinue
Remove-Item -Force artifacts/OrderPDFConverter-win-x64.zip -ErrorAction SilentlyContinue
dotnet publish src/SupplierPdfConverter.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o artifacts/OrderPDFConverter-win-x64
Compress-Archive -Path artifacts/OrderPDFConverter-win-x64/* -DestinationPath artifacts/OrderPDFConverter-win-x64.zip
```

The published folder contains `OrderPDFConverter.exe` and its runtime/native dependencies. Share the ZIP with another Windows x64 PC. The `artifacts` directory is ignored by Git.

Open or drop a selectable-text PDF. The app checks the shared page layout, renders pages locally at 450 DPI, masks the financial columns and totals, and shows editable note fields beside detected line groups. Save creates a new flattened PDF; the source is left untouched.

Save remains available when analysis is uncertain. The app shows a warning and applies broad financial-area masks on supported page geometry, starting at the table header so the document header stays visible. It extends the lower mask through detected totals labels and values. The whole page is masked when geometry or the price column cannot be verified. Notes stay enabled when their line slots remain verified and clear of the totals mask; otherwise they are omitted. Overflowing notes are skipped with a warning. Warnings stay in the app and do not appear in the supplier PDF. Fallback masks may hide unrelated content, so inspect the saved pages before using them. Every output is reopened to check page count, dimensions, and absence of an extractable text layer.

## Local diagnostic

To inspect layout structure without sharing the source PDF, run:

```powershell
dotnet run --project tools/PdfLayoutDiagnostics -- "C:\path\to\source.pdf" "C:\path\to\layout-report.json"
```

The schema 11 report contains geometry, counts, candidate roles, page classifications, footer-band candidates, and whitelisted labels only. It does not contain customer text, addresses, prices, email values, or notes. Review it locally against the rendered pages before sharing.

## PDF stack

- PdfPig 0.1.16 (Apache-2.0) extracts local text and positions.
- PDFtoImage 6.0.0 (MIT) renders with PDFium; the package supplies Windows native assets.
- SkiaSharp 4.159.0 (MIT) masks raster pages and writes the image-only PDF. PDFium is BSD-3-Clause and Apache-2.0.

All document processing stays on the local computer. OCR and network services are not used.
