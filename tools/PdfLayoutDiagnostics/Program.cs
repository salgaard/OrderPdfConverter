using System.Text.Json;
using System.Text.Json.Serialization;
using SupplierPdfConverter.Core.Diagnostics;
using SupplierPdfConverter.Core.Processing;
using SkiaSharp;
using PDFtoImage;

if (args.Length == 1 && args[0] == "--self-test-layout")
{
    return SyntheticLayoutSelfTest.Run();
}

if (args.Length == 4 && args[0] == "--render-page")
{
    try
    {
        using var source = File.OpenRead(Path.GetFullPath(args[1]));
        using var image = new FileStream(Path.GetFullPath(args[3]), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var pageNumber = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
        if (pageNumber < 1) throw new ArgumentOutOfRangeException(nameof(pageNumber));
        Conversion.SavePng(image, source, pageNumber - 1, leaveOpen: true, password: null,
            options: new RenderOptions { Dpi = 120, BackgroundColor = SKColors.White });
        return 0;
    }
    catch
    {
        Console.Error.WriteLine("Page rendering failed.");
        return 1;
    }
}

if (args.Length == 4 && args[0] == "--mask-preview")
{
    IReadOnlyList<RasterizedPage>? pages = null;
    var processed = new List<SKBitmap>();
    try
    {
        var sourcePath = Path.GetFullPath(args[1]);
        var planPath = Path.GetFullPath(args[2]);
        var outputPath = Path.GetFullPath(args[3]);
        var plan = JsonSerializer.Deserialize<IReadOnlyList<PageRedactionPlan>>(File.ReadAllText(planPath), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidDataException();
        var geometry = new PdfLayoutDiagnosticService().Analyze(sourcePath).Pages
            .Select(page => new PageGeometryInput(page.WidthPoints, page.HeightPoints)).ToArray();
        var pipeline = new LocalPdfRasterPipeline();
        pages = pipeline.Render(sourcePath, geometry);
        if (plan.Count != pages.Count)
        {
            throw new InvalidDataException();
        }

        for (var index = 0; index < pages.Count; index++)
        {
            var page = pages[index];
            var pagePlan = plan.SingleOrDefault(item => item.PageNumber == index + 1)
                ?? throw new InvalidDataException();
            processed.Add(pipeline.ApplyOpaqueMasks(page, pagePlan.OpaqueMasks));
        }

        pipeline.WriteImageOnlyPdf(outputPath, pages, processed);
        Console.WriteLine($"Created a local mask preview for {pages.Count} page(s). It contains only flattened page images.");
        return 0;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"Mask preview failed ({exception.GetType().Name}). No source text or exception details were written.");
        return 1;
    }
    finally
    {
        foreach (var bitmap in processed) bitmap.Dispose();
        if (pages is not null)
        {
            foreach (var page in pages) page.Dispose();
        }
    }
}

if (args.Length == 3 && args[0] == "--plan")
{
    try
    {
        var sourceReport = Path.GetFullPath(args[1]);
        var outputPlan = Path.GetFullPath(args[2]);
        var report = JsonSerializer.Deserialize<LayoutDiagnosticReport>(File.ReadAllText(sourceReport), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidDataException();
        var plan = new RedactionPlanBuilder().Build(report);
        var json = JsonSerializer.Serialize(plan, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        using (var stream = new FileStream(outputPlan, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream)) writer.Write(json);
        Console.WriteLine($"Prepared mask candidates for {plan.Count} page(s). No document content was read.");
        return 0;
    }
    catch
    {
        Console.Error.WriteLine("A verified mask plan could not be prepared. No source text or exception details were written.");
        return 1;
    }
}

if (args.Length != 2 || args.Any(argument => argument is "-h" or "--help"))
{
    Console.Error.WriteLine("Usage: PdfLayoutDiagnostics <source.pdf> <report.json>");
    Console.Error.WriteLine("The report contains page geometry, whitelisted labels, and layout candidates only.");
    return args.Length == 0 || args.Any(argument => argument is "-h" or "--help") ? 0 : 2;
}

try
{
    var sourcePath = Path.GetFullPath(args[0]);
    var reportPath = Path.GetFullPath(args[1]);
    if (!File.Exists(sourcePath))
    {
        Console.Error.WriteLine("The source PDF could not be opened.");
        return 2;
    }

    if (string.Equals(sourcePath, reportPath, StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine("The report path must be different from the source PDF path.");
        return 2;
    }

    var report = new PdfLayoutDiagnosticService().Analyze(sourcePath);
    var json = JsonSerializer.Serialize(report, new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    });

    // CreateNew avoids overwriting an existing file without the user's knowledge.
    using (var stream = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
    using (var writer = new StreamWriter(stream))
    {
        writer.Write(json);
    }

    Console.WriteLine($"Analyzed {report.PageCount} page(s); selectable text found on {report.PagesWithSelectableText}. No source text or file path is included in the report.");
    return 0;
}
catch
{
    // Parser exception messages can contain document data or the source path.
    Console.Error.WriteLine("Analysis failed. No source text or exception details were written.");
    return 1;
}
