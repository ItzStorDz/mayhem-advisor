using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using MayhemAdvisor.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

// Comparativa de lectores para las cartas de Mayhem en vietnamita, con el mismo juego de imágenes para todos.
//
//   dotnet run --project pruebas/ocr-bench -c Release [-- cuantas]
//
// Genera una imagen por nombre de aumento (como el nombre en la carta: texto claro sobre fondo oscuro), la lee con el
// motor de OCR de Windows en cada idioma instalado y con tres preparaciones distintas, y mide:
//   · aciertos exactos (el texto leído es el nombre) y aciertos "útiles" (lo que acepta el comparador de la app),
//   · aciertos en nombres con marcas de tono (los que fallaban),
//   · tiempo por imagen, CPU del proceso y memoria,
//   · caracteres mal leídos (CER).
// El motor de OCR de Windows no usa GPU: todo el trabajo es de CPU.
//
// Limitaciones (se apuntan en el informe): las imágenes son sintéticas, no capturas del juego, así que no incluyen el
// fondo animado del mapa, el degradado de la carta ni el escalado del juego. Tesseract y PaddleOCR no se pueden ejecutar
// aquí sin instalar binarios y modelos (ver OCR_TEST_REPORT.md).

var howMany = args.Length > 0 && int.TryParse(args[0], out var n) ? n : 120;
var showSamples = args.Contains("muestras");
var seedPath = FindFile("datos/semilla-augments.json") ?? throw new FileNotFoundException("No encuentro datos/semilla-augments.json");
var catalog = AugmentCatalog.FromList(JsonSerializer.Deserialize<List<Augment>>(File.ReadAllText(seedPath))!);

// Nombres vietnamitas distintos, repartidos por todo el catálogo (no los primeros, que son de una rareza).
var names = catalog.Augments
    .Where(a => !a.IsAnvil)
    .Select(a => a.Names.GetValueOrDefault("vi_vn") ?? "")
    .Where(s => s.Length >= 4)
    .Distinct()
    .ToList();
var sample = names.Where((_, i) => names.Count <= howMany || i % Math.Max(1, names.Count / howMany) == 0).Take(howMany).ToList();

Console.WriteLine($"Muestras: {sample.Count} nombres vietnamitas de {names.Count}");
Console.WriteLine($"Con marcas de tono: {sample.Count(hasMarks)} · con Đ/đ: {sample.Count(s => s.Contains('đ') || s.Contains('Đ'))}");

var languages = OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList();
Console.WriteLine($"Motores de OCR instalados en Windows: {(languages.Count == 0 ? "ninguno" : string.Join(", ", languages))}");
if (languages.Count == 0) { Console.WriteLine("No hay ningún motor de OCR: instala uno en Configuración → Idioma."); return 3; }

var modes = new[] { "1x", "1x+contraste", "2x", "3x" };
// Nombres del catálogo con la regla de la versión 1.9.6 (Normalize sin «đ» y Levenshtein con 0,82 fijo), para comparar.
var oldNames = names.Select(s => (Name: s, Folded: LandOld.Normalize(s))).ToList();
var results = new List<Row>();
var tmp = Path.Combine(Path.GetTempPath(), "vuamayhem-ocr-bench");
Directory.CreateDirectory(tmp);

using var font = new Font("Segoe UI", 26, FontStyle.Bold, GraphicsUnit.Pixel);
using var fontSmall = new Font("Segoe UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);

foreach (var tag in languages)
{
    var engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(tag));
    if (engine is null) { Console.WriteLine($"  {tag}: no se pudo crear el motor"); continue; }
    foreach (var mode in modes)
    {
        var proc = Process.GetCurrentProcess();
        var cpu0 = proc.TotalProcessorTime;
        var w0 = GC.GetAllocatedBytesForCurrentThread();
        var times = new List<double>();
        int exact = 0, useful = 0, oldUseful = 0, marks = 0, markTotal = 0;
        double errors = 0;
        long chars = 0;

        foreach (var name in sample)
        {
            using var image = Render(name, font, fontSmall);
            using var prepared = mode == "1x" ? new Bitmap(image) : Scale(image, 2);
            using var enhanced = mode == "2x+contraste" ? Enhance(prepared) : null;
            var sw = Stopwatch.StartNew();
            var lines = await RecognizeAsync(engine, enhanced ?? prepared);
            sw.Stop();
            times.Add(sw.Elapsed.TotalMilliseconds);

            // Como en la app: se mira línea a línea (la carta trae también el texto de la descripción, que hay que ignorar).
            var expected = VietnameseText.Fold(name);
            var folded = lines.Select(VietnameseText.Fold).Where(l => l.Length > 0).ToList();
            bool ok = folded.Any(l => VietnameseText.Accept(l, expected, out _));
            bool oldOk = folded.Any(l => oldNames.Any(n => LandOld.Similarity(LandOld.Normalize(l), n.Folded) >= 0.82));
            if (folded.Contains(expected)) exact++;
            if (ok) useful++;
            if (oldOk) oldUseful++;
            if (hasMarks(name)) { markTotal++; if (ok) marks++; }
            chars += expected.Length;
            errors += folded.Count == 0 ? expected.Length : folded.Min(l => VietnameseText.EditCost(l, expected));
            if (showSamples && exact + useful <= 3 && results.Count == 0) Console.WriteLine($"   muestra: «{name}» → «{string.Join(" | ", lines)}»");
        }

        proc.Refresh();
        results.Add(new Row(tag, mode, sample.Count, exact, useful, oldUseful, marks, markTotal,
            times.Average(), times.Max(), Text: tag,
            CpuMs: (proc.TotalProcessorTime - cpu0).TotalMilliseconds,
            AllocMb: (GC.GetAllocatedBytesForCurrentThread() - w0) / 1024.0 / 1024.0,
            Cer: chars == 0 ? 0 : errors / chars));
    }
}

// ─── Tabla ───────────────────────────────────────────────────────────────────────────────────────────────────────────
Console.WriteLine();
Console.WriteLine($"{"Motor",-8} {"Preparación",-14} {"Aceptado",9} {"Antes",8} {"Exacto",8} {"Con marcas",11} {"ms/img",8} {"máx ms",7} {"Error",6} {"CPU ms",7} {"MB",6}");
foreach (var r in results)
    Console.WriteLine($"{r.Engine,-8} {r.Mode,-14} {r.Useful,6}/{r.N,3} {r.OldUseful,6}/{r.N,3} {r.Exact,6}/{r.N,3} " +
                      $"{r.WithMarks,5}/{r.MarkN,3} {r.AvgMs,8:0.0} {r.MaxMs,7:0.0} {r.Cer,6:0.0%} {r.CpuMs,7:0} {r.AllocMb,6:0.0}");
Console.WriteLine();
Console.WriteLine("Aceptado = lo da por leído el comparador nuevo · Antes = lo mismo con la regla de la 1.9.6 · Exacto = letra a letra);");
Console.WriteLine("CER = caracteres mal leídos / caracteres del nombre · CPU ms = CPU del proceso en toda la tanda · MB = memoria reservada por la tanda");
Directory.Delete(tmp, recursive: true);
return 0;

// ─── Imagen de una carta ────────────────────────────────────────────────────────────────────────────────────────────
// Como el nombre en la carta: texto casi blanco sobre el degradado oscuro de la carta, y una pista del texto pequeño de
// la descripción debajo, que es lo que el lector tiene que ignorar.
static Bitmap Render(string name, Font font, Font small)
{
    var bmp = new Bitmap(900, 220, PixelFormat.Format32bppPArgb);
    using var g = Graphics.FromImage(bmp);
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    using (var back = new LinearGradientBrush(new Rectangle(0, 0, 900, 220), Color.FromArgb(24, 28, 52), Color.FromArgb(10, 12, 24), 90))
        g.FillRectangle(back, 0, 0, 900, 220);
    using (var pen = new Pen(Color.FromArgb(233, 185, 95), 2))
        g.DrawRectangle(pen, 1, 1, 897, 217);
    var size = g.MeasureString(name, font);
    using (var text = new SolidBrush(Color.FromArgb(245, 247, 255)))
        g.DrawString(name, font, text, (900 - size.Width) / 2, 66);
    using (var dim = new SolidBrush(Color.FromArgb(150, 156, 175)))
        g.DrawString("Obtienes 25 de poder de habilidad y 10 de prisa.", small, dim, 40, 150);
    return bmp;
}

static Bitmap Scale(Bitmap source, int scale)
{
    var big = new Bitmap(source.Width * scale, source.Height * scale, PixelFormat.Format32bppPArgb);
    using var g = Graphics.FromImage(big);
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    g.DrawImage(source, 0, 0, big.Width, big.Height);
    return big;
}

/// <summary>El mismo estirado de contraste que ScreenReader.Enhance (gris, 2 %–98 %).</summary>
static unsafe Bitmap Enhance(Bitmap source)
{
    var target = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
    var src = source.LockBits(new Rectangle(0, 0, source.Width, source.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
    var dst = target.LockBits(new Rectangle(0, 0, target.Width, target.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
    try
    {
        var histogram = new int[256];
        long pixels = 0;
        for (int y = 0; y < src.Height; y += 2)
        {
            byte* row = (byte*)src.Scan0 + (long)y * src.Stride;
            for (int x = 0; x < src.Width; x += 2)
            {
                byte* p = row + x * 4;
                histogram[(p[2] * 77 + p[1] * 150 + p[0] * 29) >> 8]++;
                pixels++;
            }
        }
        long lowCut = pixels * 2 / 100, highCut = pixels * 98 / 100, acc = 0;
        int low = 0, high = 255;
        for (int v = 0; v < 256; v++) { acc += histogram[v]; if (acc > lowCut) { low = v; break; } }
        acc = 0;
        for (int v = 0; v < 256; v++) { acc += histogram[v]; if (acc > highCut) { high = v; break; } }
        if (high - low < 24) (low, high) = (0, 255);
        var lut = new byte[256];
        for (int v = 0; v < 256; v++) lut[v] = (byte)Math.Clamp((int)Math.Round((v - low) * 255.0 / (high - low)), 0, 255);
        for (int y = 0; y < src.Height; y++)
        {
            byte* inRow = (byte*)src.Scan0 + (long)y * src.Stride;
            byte* outRow = (byte*)dst.Scan0 + (long)y * dst.Stride;
            for (int x = 0; x < src.Width; x++)
            {
                byte* p = inRow + x * 4;
                byte grey = lut[(p[2] * 77 + p[1] * 150 + p[0] * 29) >> 8];
                byte* q = outRow + x * 4;
                q[0] = q[1] = q[2] = grey;
                q[3] = 255;
            }
        }
        return target;
    }
    finally
    {
        source.UnlockBits(src);
        target.UnlockBits(dst);
    }
}

static async Task<List<string>> RecognizeAsync(OcrEngine engine, Bitmap bmp)
{
    var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
    try
    {
        var bytes = new byte[data.Stride * data.Height];
        Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        using var soft = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, bmp.Width, bmp.Height, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(soft);
        return result.Lines.Select(l => l.Text).ToList();
    }
    finally { bmp.UnlockBits(data); }
}

static bool hasMarks(string s) => s.Any(c => c is >= '\u00C0' and <= '\u1EF9');

static string? FindFile(string relative)
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir is not null)
    {
        var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(candidate)) return candidate;
        dir = dir.Parent;
    }
    return null;
}

/// <summary>La normalización y el parecido de la versión 1.9.6, solo para comparar en la tabla.</summary>
internal static class LandOld
{
    public static string Normalize(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var c in s.Normalize(System.Text.NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    public static double Similarity(string a, string b)
    {
        if (a == b) return 1;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return 1.0 - (double)prev[b.Length] / Math.Max(a.Length, b.Length);
    }
}

internal sealed record Row(string Engine, string Mode, int N, int Exact, int Useful, int OldUseful, int WithMarks, int MarkN,
    double AvgMs, double MaxMs, string Text, double CpuMs, double AllocMb, double Cer);
