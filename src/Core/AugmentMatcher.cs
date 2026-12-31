namespace MayhemAdvisor.Core;

public readonly record struct Box(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public Box Union(Box o)
    {
        int x = Math.Min(X, o.X), y = Math.Min(Y, o.Y);
        return new Box(x, y, Math.Max(Right, o.Right) - x, Math.Max(Bottom, o.Bottom) - y);
    }
}

public sealed record OcrLine(string Text, Box Bounds);
public sealed record AugmentHit(Augment Augment, Box Bounds, double Similarity);

/// <summary>
/// Busca nombres de aumentos de Mayhem entre las líneas leídas por el OCR.
/// Tolera pequeños errores de lectura y nombres partidos en dos líneas.
/// </summary>
public sealed class AugmentMatcher
{
    // El parecido mínimo ya no es un número fijo: depende del largo del nombre y admite los errores que el OCR comete de
    // verdad (0/o, 1/l, 5/s, marcas de tono perdidas). Ver VietnameseText.Accept.
    readonly List<(Augment Aug, string Name)> _names = [];
    readonly Func<int, bool>? _inMayhem;

    /// <summary>
    /// Idioma del juego («es_MX»), si se sabe. Un nombre puede ser de una carta en un idioma y de otra en otro: «A Tope» es de
    /// plata en español de México (2016) y «¡A tope!» de oro en el de España (1322). A igual parecido, la del idioma del juego.
    /// </summary>
    public string? GameLocale { get; set; }

    bool NamedInGame(Augment a, string name)
    {
        if (GameLocale is not { Length: >= 2 } locale) return false;
        string key = locale.Replace('-', '_').ToLowerInvariant();
        return a.Names.GetValueOrDefault(key.StartsWith("en") ? "default" : key) is { } real && AugmentCatalog.Normalize(real) == name;
    }

    /// <param name="inMayhem">Si el aumento sale en los datos de Mayhem. El catálogo del juego trae también los de Arena y
    /// los de modos antiguos, y algunos se llaman igual: «Icathia's Fall» es el 393 de Arena y el 1361 de Mayhem, y se leía
    /// el de Arena (sin datos ni objetos).</param>
    public AugmentMatcher(AugmentCatalog catalog, Func<int, bool>? inMayhem = null)
    {
        _inMayhem = inMayhem;
        foreach (var a in catalog.Augments)
            foreach (var n in a.Names.Values.Select(AugmentCatalog.Normalize).Distinct())
                if (n.Length >= MinLength(n)) _names.Add((a, n));
    }

    /// <summary>
    /// Letras mínimas para tener en cuenta un nombre o una línea leída: 4 en general (más cortas son palabras sueltas que
    /// aparecen por todas partes), pero 2 si van en chino o coreano, donde cada carácter es una sílaba o una palabra: en
    /// chino tradicional 99 de los 600 nombres tienen menos de 4 (opinión n.º 56: «大法師»). Con tan pocas letras, el
    /// parecido mínimo (0,82) solo lo da el nombre exacto.
    /// </summary>
    static int MinLength(string s) => s.Any(IsCjk) ? 2 : 4;

    // Al normalizar (forma D), cada sílaba coreana se separa en sus letras (jamo): también cuentan.
    static bool IsCjk(char c) => c is >= '\u1100' and <= '\u11ff' // coreano (jamo)
                                 or >= '\u3040' and <= '\u30ff'   // japonés (kana)
                                 or >= '\u3130' and <= '\u318f'   // coreano (jamo de compatibilidad)
                                 or >= '\u3400' and <= '\u9fff'   // chino (Han)
                                 or >= '\uac00' and <= '\ud7af';  // coreano (sílabas)

    /// <summary>
    /// El lector de Windows lee los «¡» del principio como «i»: «¡¡¡ABEJAS!!!» salía «iiiABEJAS!!!» y no se reconocía. Se prueba
    /// también sin ellas (además de tal cual, no en su lugar). Null si no empieza así.
    /// </summary>
    static string? WithoutOpeningMarks(string text)
    {
        var t = text.TrimStart();
        int n = 0;
        while (n < t.Length && t[n] is ('i' or '¡' or '!')) n++;
        // Ningún nombre empieza por «ii»; una sola «i» solo es un «¡» si detrás va una mayúscula («iA tope!»).
        return n < t.Length && (n >= 2 || n == 1 && char.IsUpper(t[1])) ? t[n..] : null;
    }

    public List<AugmentHit> Find(IReadOnlyList<OcrLine> lines)
    {
        // Candidatos: cada línea sola y cada línea unida con la de justo debajo (nombres largos que se parten).
        var candidates = new List<(string Text, Box Box)>();
        for (int i = 0; i < lines.Count; i++)
        {
            var a = lines[i];
            candidates.Add((AugmentCatalog.Normalize(a.Text), a.Bounds));
            if (WithoutOpeningMarks(a.Text) is { } clean) candidates.Add((AugmentCatalog.Normalize(clean), a.Bounds));
            for (int j = 0; j < lines.Count; j++)
            {
                var b = lines[j];
                bool below = b.Bounds.Y > a.Bounds.Y && b.Bounds.Y - a.Bounds.Bottom < a.Bounds.Height * 1.2;
                bool alignedX = Math.Abs((a.Bounds.X + a.Bounds.Right) / 2 - (b.Bounds.X + b.Bounds.Right) / 2) < a.Bounds.Height * 3;
                if (i != j && below && alignedX)
                    candidates.Add((AugmentCatalog.Normalize(a.Text + b.Text), a.Bounds.Union(b.Bounds)));
            }
        }

        var best = new Dictionary<int, AugmentHit>();
        var inGame = new HashSet<int>(); // los reconocidos por su nombre en el idioma del juego
        foreach (var (text, box) in candidates)
        {
            if (text.Length < MinLength(text)) continue;
            foreach (var (aug, name) in _names)
            {
                if (Math.Abs(text.Length - name.Length) > Math.Max(3, name.Length / 3)) continue;
                if (!VietnameseText.Accept(text, name, out double sim)) continue;
                if (!best.TryGetValue(aug.Id, out var prev) || sim > prev.Similarity)
                {
                    best[aug.Id] = new AugmentHit(aug, box, sim);
                    inGame.Remove(aug.Id);
                }
                if (sim >= best[aug.Id].Similarity && NamedInGame(aug, name)) inGame.Add(aug.Id);
            }
        }

        // Si dos aumentos caen en el mismo sitio, nos quedamos con el más parecido.
        // Con dos igual de parecidos (se llaman igual), el que sale en Mayhem.
        var hits = new List<AugmentHit>();
        foreach (var h in best.Values.OrderByDescending(h => h.Similarity).ThenByDescending(h => _inMayhem?.Invoke(h.Augment.Id) == true)
                     .ThenByDescending(h => inGame.Contains(h.Augment.Id)))
            if (!hits.Any(o => Overlaps(o.Bounds, h.Bounds))) hits.Add(h);

        // Los nombres de las cartas están todos en la misma fila. Un nombre de aumento que sale en la
        // descripción de otra carta (más abajo) no es una carta: nos quedamos con la fila más poblada.
        if (hits.Count >= 3)
        {
            var row = hits
                .Select(h => hits.Where(o => Math.Abs(o.Bounds.Y - h.Bounds.Y) <= Math.Max(h.Bounds.Height, o.Bounds.Height) * 1.5).ToList())
                .OrderByDescending(g => g.Count).ThenByDescending(g => g.Sum(x => x.Similarity))
                .First();
            if (row.Count >= 2) hits = row;
        }
        // Las cartas de una misma tanda son todas de la misma rareza. Si dos aumentos de Mayhem se llaman igual (en español
        // «¡Estadísticas sobre Estadísticas!» es uno de oro y otro prismático; en portugués «Sobrecarga»), el de la rareza
        // de las otras cartas.
        for (int i = 0; i < hits.Count && hits.Count >= 2; i++)
        {
            var h = hits[i];
            var others = hits.Where(o => o != h).GroupBy(o => o.Augment.Rarity).OrderByDescending(g => g.Count()).ToList();
            if (others.Count != 1 || others[0].Key == h.Augment.Rarity) continue; // las demás no coinciden entre sí, o ya encaja
            bool Known(AugmentHit x) => _inMayhem?.Invoke(x.Augment.Id) == true;
            var twin = best.Values.FirstOrDefault(o => o.Augment.Id != h.Augment.Id && o.Augment.Rarity == others[0].Key
                && Math.Abs(o.Similarity - h.Similarity) < 1e-9 && Overlaps(o.Bounds, h.Bounds) && (Known(o) || !Known(h)));
            if (twin is not null) hits[i] = twin;
        }
        return hits.OrderByDescending(h => h.Similarity).Take(4).OrderBy(h => h.Bounds.X).ToList();
    }

    static bool Overlaps(Box a, Box b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    /// <summary>
    /// 1 = idénticos, 0 = nada que ver: distancia de Levenshtein con los pesos de <see cref="VietnameseText"/> (una letra
    /// que el OCR confunde con otra cuenta menos que una letra distinta).
    /// </summary>
    public static double Similarity(string a, string b) => VietnameseText.Similarity(a, b);
}
