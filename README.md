# Supplier PDF Converter

Local Windows WPF application for preparing supplier copies of recurring purchase and return orders.

## Run

Requires the .NET 10 SDK and Windows desktop runtime.

```powershell
dotnet run --project src/SupplierPdfConverter.App
```

Open or drop a selectable-text PDF. The app checks the shared page layout, renders pages locally at 450 DPI, masks the verified financial column and final-page totals, and shows editable note fields beside detected line groups. Save creates a new flattened PDF; the source is left untouched.

When mask or note positions cannot be verified, the app still shows a conspicuous review-only preview and disables export. Verified output is reopened to check page count, dimensions, and absence of an extractable text layer.

## Local diagnostic

To inspect layout structure without sharing the source PDF, run:

```powershell
dotnet run --project tools/PdfLayoutDiagnostics -- "C:\path\to\source.pdf" "C:\path\to\layout-report.json"
```

The report contains geometry and whitelisted labels only. It does not contain customer text, addresses, prices, email values, or notes.

## PDF stack

- PdfPig 0.1.16 (Apache-2.0) extracts local text and positions.
- PDFtoImage 6.0.0 (MIT) renders with PDFium; the package supplies Windows native assets.
- SkiaSharp 4.159.0 (MIT) masks raster pages and writes the image-only PDF. PDFium is BSD-3-Clause and Apache-2.0.

All document processing stays on the local computer. OCR and network services are not used.
