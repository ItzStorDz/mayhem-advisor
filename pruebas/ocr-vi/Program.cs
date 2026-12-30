using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MayhemAdvisor.Core;

// Pruebas del lector de cartas en vietnamita (y del re-roll), sin abrir el juego ni capturar la pantalla.
//
//   dotnet run --project pruebas/ocr-vi -c Release [-- detalle]
//
// Comprueba:
//   1. Normalización (Fold): marcas de tono, đ/Đ, NFC/NFD, mayúsculas, signos y espacios.
//   2. Todas las cartas del catálogo: el nombre vietnamita tal cual se lee.
//   3. Los mismos nombres sin marcas de tono ni «đ» (lo que devuelve el OCR de Windows, que no tiene motor vietnamita).
//   4. Errores reales del OCR (0/o, 1/l, letras cambiadas) y nombres partidos en dos líneas.
//   5. Que no se acepte cualquier cosa: textos que no son aumentos.
//   6. 3 cartas y 4 cartas (Headliner «Maestro»).
//   7. Re-roll: se reconoce la carta nueva y se descarta la vieja si su nombre no se lee (CardSlotGuard).

var detail = args.Contains("detalle");
var root = FindFile("datos/semilla-augments.json")
           ?? throw new FileNotFoundException("No encuentro datos/semilla-augments.json (ejecuta desde el repositorio).");
var catalog = AugmentCatalog.FromList(JsonSerializer.Deserialize<List<Augment>>(File.ReadAllText(root))!);
var matcher = new AugmentMatcher(catalog, _ => true);

int pass = 0, fail = 0;
var failures = new List<string>();

void Check(string what, bool ok, string? info = null)
{
    if (ok) { pass++; if (detail) Console.WriteLine($"  ok   {what}"); }
    else { fail++; failures.Add(what + (info is null ? "" : $" → {info}")); Console.WriteLine($"  FALLO {what}{(info is null ? "" : $" → {info}")}"); }
}

// ─── 1. Normalización ────────────────────────────────────────────────────────────────────────────────────────────────
Console.WriteLine("\n1. Normalización de texto vietnamita");
Check("Fold quita las marcas de tono", VietnameseText.Fold("Ngọn Lửa Song Sinh") == "ngonluasongsinh", VietnameseText.Fold("Ngọn Lửa Song Sinh"));
Check("Fold cambia Đ y đ por d", VietnameseText.Fold("Đến Giờ Đồ Sát") == "dengiodosat", VietnameseText.Fold("Đến Giờ Đồ Sát"));
Check("Fold ignora mayúsculas", VietnameseText.Fold("NGỌN LỬA") == "ngonlua");
Check("Fold ignora signos y espacios de más", VietnameseText.Fold("  Nếm   Mùi Đau Thương!  ") == "nemmuidauthuong");
Check("NFC y NFD dan lo mismo",
    VietnameseText.Fold("Ngọn".Normalize(NormalizationForm.FormC)) == VietnameseText.Fold("Ngọn".Normalize(NormalizationForm.FormD)));
Check("Una marca suelta (o + punto abajo) se quita entera", VietnameseText.Fold("ngo\u0323n") == "ngon", VietnameseText.Fold("ngo\u0323n"));
Check("La ð del OCR cuenta como đ", VietnameseText.Fold("ðồ sát") == "dosat", VietnameseText.Fold("ðồ sát"));

// ─── 2-3. Todos los nombres del catálogo, con y sin marcas ──────────────────────────────────────────────────────────
var withVi = catalog.Augments
    .Select(a => (Augment: a, Name: a.Names.GetValueOrDefault("vi_vn") ?? ""))
    .Where(x => x.Name.Length >= 4 && !x.Augment.IsAnvil)
    .ToList();
// ─── 0. Comparación con la regla anterior (la que fallaba) ──────────────────────────────────────────────────────────
// La versión 1.9.6 comparaba con la distancia de Levenshtein normalizada y un mínimo fijo de 0,82, y su Normalize no
// cambiaba «đ» por «d». Aquí se cuenta cuántos nombres del catálogo reconoce esa regla frente a la nueva, con el mismo
// texto de entrada (el nombre sin marcas de tono, que es lo que da el OCR de Windows).
Console.WriteLine("\n0. Antes / después (mismo texto de entrada, sin marcas de tono)");
int oldOk = 0, newOk = 0, total = 0;
foreach (var (_, name) in withVi)
{
    var target = OldNormalize(name);
    total++;
    if (target == OldNormalize(StripAll(name))
        || 1.0 - (double)OldLevenshtein(OldNormalize(StripAll(name)), target) / Math.Max(target.Length, 1) >= 0.82) oldOk++;
    if (VietnameseText.Accept(VietnameseText.Fold(StripAll(name)), VietnameseText.Fold(name), out _)) newOk++;
}
Console.WriteLine($"   Regla anterior (1.9.6): {oldOk}/{total} nombres aceptados · regla nueva: {newOk}/{total}");
Check($"La regla nueva reconoce más nombres ({newOk} frente a {oldOk})", newOk > oldOk);

Console.WriteLine($"\n2. Catálogo vietnamita completo ({withVi.Count} aumentos)");

int exactOk = 0, strippedOk = 0, strippedTotal = 0;
foreach (var (aug, name) in withVi)
{
    // Nombre tal cual (con marcas): tiene que salir siempre.
    var hits = matcher.Find([Line(name, 1280, 520)]);
    if (hits.Any(h => SameName(h.Augment, name))) exactOk++;
    else failures.Add($"catálogo: no reconoce «{name}» (id {aug.Id})");

    // Sin marcas ni «đ»: es lo que devuelve el OCR de Windows con el motor de otro idioma.
    var stripped = StripAll(name);
    if (VietnameseText.Fold(stripped) == VietnameseText.Fold(name))
    {
        strippedTotal++;
        var hits2 = matcher.Find([Line(stripped, 1280, 520)]);
        if (hits2.Any(h => SameName(h.Augment, name))) strippedOk++;
        else failures.Add($"sin marcas: no reconoce «{stripped}» (era «{name}»)");
    }
}
Check($"{withVi.Count} nombres con marcas reconocidos", exactOk == withVi.Count, $"{exactOk}/{withVi.Count}");
Check($"{strippedTotal} nombres sin marcas reconocidos", strippedOk == strippedTotal, $"{strippedOk}/{strippedTotal}");
fail += withVi.Count - exactOk + strippedTotal - strippedOk;

// ─── 4. Errores reales del OCR ──────────────────────────────────────────────────────────────────────────────────────
Console.WriteLine("\n3. Errores del OCR (confusiones de letras y nombres partidos)");

// El caso que abrió el informe: «Ngọn Lửa Song Sinh» no se reconocía.
Check("Ngọn Lửa Song Sinh se reconoce", Found("Ngọn Lửa Song Sinh", "Ngọn Lửa Song Sinh"));
Check("Ngọn Lửa Song Sinh sin marcas", Found("Ngon Lua Song Sinh", "Ngọn Lửa Song Sinh"));
Check("Ngọn Lửa Song Sinh con una letra mal (Lira)", Found("Ngọn Lira Song Sinh", "Ngọn Lửa Song Sinh"));
Check("Ngọn Lửa Song Sinh con 0 en vez de o", Found("Ng0n Lửa Song Sinh", "Ngọn Lửa Song Sinh"));
Check("Nombre con Đ leído como D", Found("Den Gio Do Sat", "Đến Giờ Đồ Sát"));

// Nombres partidos en dos líneas (el juego parte los largos).
{
    var box1 = new Box(1000, 500, 200, 30);
    var box2 = new Box(1040, 536, 160, 30);
    var hits = matcher.Find([new OcrLine("Ngọn Lửa", box1), new OcrLine("Song Sinh", box2)]);
    Check("Nombre partido en dos líneas", hits.Any(h => SameName(h.Augment, "Ngọn Lửa Song Sinh")),
        string.Join(" | ", hits.Select(h => h.Augment.Name)));
}

// Errores que NO deben aceptarse: otra carta, o texto que no es un aumento.
Console.WriteLine("\n4. Lo que no debe aceptarse");
foreach (var text in new[] { "Danse Macabre", "Goliat", "Barrera Azul", "Sonata", "Locomotora", "zzzzz", "Vulnerabilidad" })
{
    var hits = matcher.Find([Line(text, 1280, 520)]);
    // «Vulnerabilidad» sí puede ser una carta de verdad en español: se acepta si existe en el catálogo.
    bool exists = catalog.Augments.Any(a => a.Names.Values.Any(n => VietnameseText.Fold(n) == VietnameseText.Fold(text)));
    Check($"«{text}» {(exists ? "existe: se acepta" : "no existe: se rechaza")}", hits.Count > 0 == exists,
        hits.Count > 0 ? hits[0].Augment.Name : "sin coincidencias");
}

// ─── 6. Tres y cuatro cartas ────────────────────────────────────────────────────────────────────────────────────────
Console.WriteLine("\n5. 3 cartas y 4 cartas (Maestro)");
var three = Names(3);
{
    var hits = matcher.Find([Line(three[0], 790, 520), Line(three[1], 1280, 520), Line(three[2], 1770, 520)]);
    Check("3 cartas reconocidas", hits.Count == 3, $"{hits.Count}: {string.Join(" | ", hits.Select(h => h.Augment.Name))}");
    Check("3 cartas: en orden de izquierda a derecha", hits.Select(h => h.Bounds.X).SequenceEqual(hits.Select(h => h.Bounds.X).Order()),
        string.Join(",", hits.Select(h => h.Bounds.X)));
}
{
    var four = Names(4);
    var hits = matcher.Find([Line(four[0], 540, 520), Line(four[1], 1030, 520), Line(four[2], 1530, 520), Line(four[3], 2020, 520)]);
    Check("4 cartas reconocidas", hits.Count == 4, $"{hits.Count}: {string.Join(" | ", hits.Select(h => h.Augment.Name))}");
    // Y se deduce la separación de las 4 cartas (CardLayout.FourGap), que es lo que usa la app para no descartarlas.
    double h = 1440, center = 2560 / 2.0;
    var gap = CardLayout.FourGap(hits.Select(x => (x.Bounds.X + x.Bounds.Width / 2 - center) / h).ToList());
    Check("Se deduce la separación de 4 cartas", gap is > 0, gap?.ToString("0.000") ?? "null");
    Check("Las 4 cartas caen en sus columnas", gap is { } g && hits.All(h2 => CardLayout.OffFour((h2.Bounds.X + h2.Bounds.Width / 2 - center) / h, g) <= CardLayout.Tolerance));
}

// ─── 7. Re-roll ──────────────────────────────────────────────────────────────────────────────────────────────────────
Console.WriteLine("\n6. Re-roll");
var before = Names(3);
var rerolled = withVi.Select(x => x.Name).Distinct().First(n => !before.Contains(n));
var after = new[] { before[0], rerolled, before[2] }; // cambia solo la del centro
{
    var first = matcher.Find([Line(before[0], 790, 520), Line(before[1], 1280, 520), Line(before[2], 1770, 520)]);
    var then = matcher.Find([Line(after[0], 790, 520), Line(after[1], 1280, 520), Line(after[2], 1770, 520)]);
    Check("Tras el re-roll se lee la carta nueva", then.Any(h => SameName(h.Augment, after[1])),
        string.Join(" | ", then.Select(h => h.Augment.Name)));
    Check("Tras el re-roll no queda la carta vieja", !then.Any(h => SameName(h.Augment, before[1]) && !SameFolded(before[1], after[1])),
        string.Join(" | ", then.Select(h => h.Augment.Name)));
    Check("Las otras dos cartas siguen igual", then.Any(h => SameName(h.Augment, before[0])) && then.Any(h => SameName(h.Augment, before[2])));
}

// El re-roll cuyo nombre no se lee: la huella de los píxeles decide (CardSlotGuard).
{
    var guard = new CardSlotGuard();
    guard.Confirm(101, 0xAAAA);
    Check("Sin cambios en pantalla la carta se mantiene", guard.Check(101, 0xAAAA) == CardSlotGuard.Verdict.Keep);
    Check("Un solo cambio no basta (animación del re-roll)", guard.Check(101, 0xBBBB) == CardSlotGuard.Verdict.Keep);
    Check("Dos cambios seguidos: la carta es vieja", guard.Check(101, 0xBBBB) == CardSlotGuard.Verdict.Invalidate);
    guard.Confirm(101, 0xBBBB);
    Check("Leída otra vez: vuelve a ser buena", guard.Check(101, 0xBBBB) == CardSlotGuard.Verdict.Keep);
    guard.Forget(101);
    Check("Olvidada: se empieza de cero", guard.Check(101, 0xCCCC) == CardSlotGuard.Verdict.Keep && guard.Count == 1);

    // Secuencia completa de una vuelta del lector: 3 cartas, re-roll de la del centro, nombre nuevo ilegible.
    guard.Reset();
    foreach (var id in new[] { 1, 2, 3 }) guard.Confirm(id, (ulong)id * 10);
    var verdicts = new List<CardSlotGuard.Verdict>();
    for (int i = 0; i < 3; i++)
    {
        verdicts.Add(guard.Check(1, 10));
        verdicts.Add(guard.Check(2, 999)); // la del centro cambió en pantalla y no se lee
        verdicts.Add(guard.Check(3, 30));
    }
    Check("Solo se invalida la carta que cambió",
        verdicts.Where((v, i) => i % 3 != 1).All(v => v == CardSlotGuard.Verdict.Keep)
        && verdicts.Where((v, i) => i % 3 == 1).Last() == CardSlotGuard.Verdict.Invalidate);
}

// ─── Rendimiento del comparador ────────────────────────────────────────────────────────────────────────────────────
// El comparador corre en cada lectura de pantalla (hasta 10 por segundo en partida), así que lo que cuesta importa.
Console.WriteLine("\n8. Coste del comparador (30 líneas de una pantalla de cartas)");
{
    var names30 = withVi.Select(x => x.Name).Distinct().ToList();
    var screenLines = new List<OcrLine>();
    for (int i = 0; i < 30; i++)
    {
        var name = names30[i % names30.Count];
        // La mitad con el texto tal cual y la otra mitad como lo deja el OCR de Windows (sin marcas y con erratas).
        var text = i % 2 == 0 ? name : StripAll(name)[..Math.Max(4, StripAll(name).Length - (i % 3))] + "x";
        screenLines.Add(Line(text, 700 + i * 40, 500 + (i % 4) * 40));
    }
    var oldNamesFolded = names30.Select(OldNormalize).ToList();
    // Los mismos candidatos que arma el comparador: cada línea y cada par de líneas alineadas (nombres partidos).
    var oldCandidates = new List<(string Text, Box Box)>();
    for (int i = 0; i < screenLines.Count; i++)
    {
        var a = screenLines[i];
        oldCandidates.Add((OldNormalize(a.Text), a.Bounds));
        for (int j = 0; j < screenLines.Count; j++) oldCandidates.Add((OldNormalize(a.Text + screenLines[j].Text), a.Bounds));
    }

    int OldScan()
    {
        int hits = 0;
        foreach (var (text, _) in oldCandidates)
        {
            if (text.Length < 4) continue;
            foreach (var name in oldNamesFolded)
            {
                if (Math.Abs(text.Length - name.Length) > Math.Max(2, name.Length / 4)) continue;
                if (1.0 - (double)OldLevenshtein(text, name) / Math.Max(text.Length, name.Length) >= 0.82) { hits++; break; }
            }
        }
        return hits;
    }

    matcher.Find(screenLines); // calentar (JIT)
    OldScan();
    const int runs = 200;
    var sw = Stopwatch.StartNew();
    for (int i = 0; i < runs; i++) matcher.Find(screenLines);
    double newMs = sw.Elapsed.TotalMilliseconds / runs;
    sw.Restart();
    for (int i = 0; i < runs; i++) OldScan();
    double oldMs = sw.Elapsed.TotalMilliseconds / runs;

    Console.WriteLine($"   Regla anterior (1.9.6): {oldMs:0.00} ms por lectura · regla nueva: {newMs:0.00} ms por lectura");
    Console.WriteLine($"   Diferencia: {newMs - oldMs:+0.00;-0.00} ms ({(newMs / Math.Max(oldMs, 0.001) - 1) * 100:+0;-0} %)");
}

// ─── Resumen ────────────────────────────────────────────────────────────────────────────────────────────────────────
Console.WriteLine($"\n{(fail == 0 ? "TODO CORRECTO" : "HAY FALLOS")}: {pass} correctos, {fail} fallos");
if (fail + pass == 0) Environment.Exit(2);
foreach (var f in failures.Take(40)) Console.WriteLine($"  · {f}");
if (failures.Count > 40) Console.WriteLine($"  … y {failures.Count - 40} más");
return fail == 0 ? 0 : 1;

// ─── Ayudas ─────────────────────────────────────────────────────────────────────────────────────────────────────────

bool Found(string ocr, string expected) => matcher.Find([Line(ocr, 1280, 520)]).Any(h => SameName(h.Augment, expected));

static string NameOf(Augment a) => a.Names.GetValueOrDefault("vi_vn") ?? a.Names.GetValueOrDefault("default") ?? a.ApiName;

bool SameName(Augment a, string name) => SameFolded(NameOf(a), name);

static bool SameFolded(string a, string b) => VietnameseText.Fold(a) == VietnameseText.Fold(b);

static OcrLine Line(string text, int centerX, int y, int height = 30)
{
    int width = Math.Max(height, text.Length * height / 2);
    return new OcrLine(text, new Box(centerX - width / 2, y, width, height));
}

// Nombres de aumentos distintos, para las pruebas de 3 y 4 cartas.
List<string> Names(int count) => withVi.Select(x => x.Name).Distinct().Take(count).ToList();

// Quita todas las marcas de tono y cambia đ/Đ por d: lo que devuelve un motor OCR sin vietnamita.
static string StripAll(string s)
{
    var sb = new StringBuilder();
    foreach (var c in s.Normalize(NormalizationForm.FormD))
    {
        if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
        sb.Append(c switch { 'đ' => 'd', 'Đ' => 'D', _ => char.ToUpperInvariant(c) == 'Đ' ? 'D' : c });
    }
    return sb.ToString().Normalize(NormalizationForm.FormC);
}

// La normalización y la distancia de la versión 1.9.6, copiadas aquí solo para comparar.
static string OldNormalize(string s)
{
    var sb = new StringBuilder(s.Length);
    foreach (var c in s.Normalize(NormalizationForm.FormD))
    {
        if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
        if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
    }
    return sb.ToString();
}

static int OldLevenshtein(string a, string b)
{
    if (a == b) return 0;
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
    return prev[b.Length];
}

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
