// ¿Reconoce la app las cartas con el juego en cada idioma? (1.9.8: turco y ruso, opiniones 47 y 48). Para cada aumento de
// Mayhem dibuja su nombre como en una carta (blanco sobre oscuro, 3 cartas en fila), lo lee con el lector de Windows (OCR)
// de este PC, como hace la app en el juego, y mira si AugmentMatcher da el aumento correcto.
//   MAYHEM_DATA_DIR=<carpeta de pruebas> dotnet run --project pruebas\idiomas-cartas -c Release [-- tr_tr ru_ru es_mx ...]
// IDIOMAS_SIN_OCR=1: sin lector, la app recibe los nombres exactos (para idiomas cuyo lector no tiene este PC, como el
// chino o el coreano: comprueba que se reconocen, también los de menos de 4 letras, y que no se confunden).
// El lector de Windows que se usa: el del idioma si este PC lo tiene (Configuración → Idioma), si no el mismo que elegiría
// la app (ScreenReader.Create: es-MX, es-ES, los del perfil, en-US). El ruso solo se puede leer con el lector de ruso.
using System.Drawing;
using System.Drawing.Imaging;
using MayhemAdvisor.Core;
using Windows.Graphics.Imaging;
using OcrEngine = Windows.Media.Ocr.OcrEngine;
using OcrLine = MayhemAdvisor.Core.OcrLine;

if (Environment.GetEnvironmentVariable("MAYHEM_DATA_DIR") is not { Length: > 0 })
{
    Console.WriteLine("Falta MAYHEM_DATA_DIR (una carpeta de pruebas).");
    return 1;
}
string[] locales = args.Length > 0 ? args : ["tr_tr", "ru_ru", "es_mx", "default"];
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
var catalog = await AugmentCatalog.LoadAsync(http);
var table = MayhemAugments.Load(DataFiles.Resolve("mayhem-augments.json"));
var matcher = new AugmentMatcher(catalog, id => table.HasAugment(id));
var mayhem = catalog.Augments.Where(a => !a.IsAnvil && table.HasAugment(a.Id)).ToList();
Console.WriteLine($"OCR de este PC: {string.Join(", ", OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag))}");
Console.WriteLine($"{mayhem.Count} aumentos de Mayhem en el catálogo");

int fails = 0;
foreach (var locale in locales)
{
    matcher.GameLocale = locale == "default" ? "en_US" : locale;
    string tag = locale switch { "default" => "en-US", "es_mx" => "es-MX", _ => locale.Replace('_', '-') };
    var engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(tag));
    string how = engine is not null ? $"lector de {tag}" : "lector que elegiría la app";
    engine ??= OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("es-MX"))
               ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("es-ES"))
               ?? OcrEngine.TryCreateFromUserProfileLanguages();
    var named = mayhem.Where(a => a.Names.TryGetValue(locale, out var n) && n.Length > 0).ToList();
    if (named.Count == 0) { Console.WriteLine($"FALLO  {locale}: el catálogo no tiene nombres en este idioma"); fails++; continue; }

    int ok = 0, wrong = 0, none = 0;
    var bad = new List<string>();
    for (int i = 0; i < named.Count; i += 3)
    {
        var trio = named.Skip(i).Take(3).ToList();
        var lines = Environment.GetEnvironmentVariable("IDIOMAS_SIN_OCR") == "1"
            ? trio.Select((a, k) => new OcrLine(a.Names[locale], new Box(300 + k * 600 - 120, 95, 240, 30))).ToList()
            : await ReadCardsAsync(engine!, trio.Select(a => a.Names[locale]).ToList());
        var hits = matcher.Find(lines).OrderBy(h => h.Bounds.X).ToList();
        for (int k = 0; k < trio.Count; k++)
        {
            int cx = 300 + k * 600;
            var hit = hits.FirstOrDefault(h => Math.Abs(h.Bounds.X + h.Bounds.Width / 2 - cx) < 250);
            if (hit is null) { none++; if (bad.Count < 6) bad.Add($"«{trio[k].Names[locale]}» sin reconocer (leído: {string.Join(" | ", lines.Where(l => Math.Abs(l.Bounds.X + l.Bounds.Width / 2 - cx) < 250).Select(l => l.Text))})"); }
            else if (hit.Augment.Id == trio[k].Id || hit.Augment.Names.Values.Contains(trio[k].Names[locale])) ok++;
            else { wrong++; if (bad.Count < 6) bad.Add($"«{trio[k].Names[locale]}» tomado por «{hit.Augment.Name}»"); }
        }
    }
    double rate = (double)ok / named.Count;
    // Sin el lector de ese idioma en este PC (la app usa el del idioma del juego cuando Windows lo tiene) se dice cuánto se
    // lee igualmente, sin contarlo como fallo: el ruso no puede salir (otro alfabeto); el turco, en parte (2026-12-05: 81,8 %
    // con el lector en español). Confundir una carta con otra sí es fallo siempre.
    bool withoutReader = !how.StartsWith("lector de") && Environment.GetEnvironmentVariable("IDIOMAS_SIN_OCR") != "1";
    string verdict = wrong > named.Count / 50 ? "FALLO " : withoutReader ? "AVISO " : rate >= 0.9 ? "ok    " : "FALLO ";
    if (verdict == "FALLO ") fails++;
    Console.WriteLine($"{verdict} {locale} ({how}): {ok} de {named.Count} reconocidos ({rate:P1}) · {wrong} confundidos · {none} sin reconocer");
    foreach (var b in bad) Console.WriteLine("         " + b);
}
Console.WriteLine(fails == 0 ? "TODO BIEN" : $"{fails} FALLOS");
return fails;

// Tres nombres en fila como en las cartas del juego (2560 px de ancho, nombres a la misma altura) y su lectura con el OCR.
static async Task<List<OcrLine>> ReadCardsAsync(OcrEngine engine, List<string> names)
{
    using var bmp = new Bitmap(1800, 220, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp))
    {
        g.Clear(Color.FromArgb(22, 18, 40));
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font = new Font("Segoe UI", 27, FontStyle.Bold, GraphicsUnit.Pixel);
        for (int k = 0; k < names.Count; k++)
        {
            var size = g.MeasureString(names[k], font);
            g.DrawString(names[k], font, Brushes.White, 300 + k * 600 - size.Width / 2, 95);
        }
    }
    using var ms = new MemoryStream();
    bmp.Save(ms, ImageFormat.Png);
    ms.Position = 0;
    var decoder = await BitmapDecoder.CreateAsync(ms.AsRandomAccessStream());
    using var soft = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
    var result = await engine.RecognizeAsync(soft);
    return result.Lines.Select(l =>
    {
        var r = l.Words.Select(w => w.BoundingRect).ToList();
        int x = (int)r.Min(b => b.X), y = (int)r.Min(b => b.Y);
        return new OcrLine(l.Text, new Box(x, y, (int)r.Max(b => b.X + b.Width) - x, (int)r.Max(b => b.Y + b.Height) - y));
    }).ToList();
}
